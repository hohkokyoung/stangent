namespace Stangent.Core.Tests;

/// <summary>plugin/scripts/fix-run.sh with fake claude and stangent (D112): the fix loop's driver (D350).</summary>
public sealed class FixRunDriverTests : IDisposable
{
    const string Script = "plugin/scripts/fix-run.sh";
    const string Started = """{"ok":true,"result":{"key":"K-1","branch":"stangent/fix-K-1","warnings":["the base moved"]}}""";

    readonly DriverRig rig = new();
    readonly string wt;

    public FixRunDriverTests()
    {
        rig.Put(".stangent/fix/K-1/work/input.md", "FIX-INPUT");
        wt = Path.GetDirectoryName(rig.Put(".stangent/fix/K-1/worktree/README.md", "wt"))!;
    }

    public void Dispose() => rig.Dispose();

    string Step(string status, string action, double budget = 1, Action<System.Text.Json.Nodes.JsonObject>? limits = null)
    {
        var step = StepNode(status, action, budget);
        limits?.Invoke(step["result"]!["next"]!["limits"]!.AsObject());
        return step.ToJsonString();
    }

    System.Text.Json.Nodes.JsonObject StepNode(string status, string action, double budget) => new System.Text.Json.Nodes.JsonObject
    {
        ["ok"] = status != "retry",
        ["result"] = new System.Text.Json.Nodes.JsonObject
        {
            ["key"] = "K-1", ["status"] = status,
            ["next"] = new System.Text.Json.Nodes.JsonObject
            {
                ["action"] = action, ["agent"] = "stangent-fixer", ["schema"] = "fixer-output.v1.json",
                ["input"] = ".stangent/fix/K-1/work/input.md", ["output"] = ".stangent/fix/K-1/work/output.json",
                ["limits"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["cwd"] = wt, ["tools"] = "Read,Grep,Glob,Edit,Write,Bash",
                    ["allowedTools"] = new System.Text.Json.Nodes.JsonArray($"Read(/{wt}/**)", $"Edit(/{wt}/**)", "Bash(dotnet build T.csproj:*)"),
                    ["disallowedTools"] = new System.Text.Json.Nodes.JsonArray($"Edit(/{wt}/T/Test.cs)"),
                    ["permissionMode"] = "dontAsk", ["maxTurns"] = 30, ["maxBudgetUsd"] = budget,
                },
            },
        },
    };

    static string Report(string reason) => "{\"ok\":true,\"result\":{\"key\":\"K-1\",\"stop\":{\"reason\":\"" + reason + "\",\"detail\":\"x\"}}}";

    void Steps(string checks, string reason = "fixed") => rig.Stangent($"""
        "fix start K-1") echo '{Started}' ;;
        "fix prepare K-1 --context files") echo '{Step("prepared", "run")}' ;;
        "fix prepare K-1 --context ticket") echo '{Step("prepared", "run", 0.6)}' ;;
        {checks}
        "fix report K-1") echo '{Report(reason)}' ;;
        """);

    [Fact]
    public void A_ticket_runs_the_fixer_in_its_worktree_under_its_caps_then_checks_and_reports()
    {
        if (OperatingSystem.IsWindows()) return;
        Steps($"""
            "fix check K-1 --usage "*) cp "$5" "$FAKE_DIR/usage"; echo '{Step("fixed", "none")}' ;;
            """);
        var result = rig.Run(Script, "K-1");

        Assert.Equal(0, result.Exit);
        Assert.Contains("started\tK-1\tstart", result.Out);
        Assert.Contains("fixed\tK-1\tcheck", result.Out);
        Assert.EndsWith("fixed\tK-1\tfix\n", result.Out);
        Assert.Contains("note: K-1: the base moved", result.Err);
        var claude = Assert.Single(rig.ClaudeCalls());
        Assert.DoesNotContain("--agent", claude);   // D354: an agent's tools list drops StructuredOutput
        Assert.DoesNotContain("--plugin-dir", claude);
        Assert.Contains("--model claude-sonnet-5-5 --effort medium", claude);   // D348, unless a flag says otherwise
        Assert.Contains("--max-turns 30 --max-budget-usd 1", claude);
        Assert.Contains($"--disallowedTools Edit(/{wt}/T/Test.cs)", claude);
        Assert.Contains("--json-schema", claude);
        // D684 merges a sandbox into these settings when the limits carry one (tested on its own below): still no settings
        // files and no auto memory.
        Assert.Contains("--setting-sources  --settings {\"autoMemoryEnabled\":false", claude);
        Assert.Contains("claude-cwd " + rig.RealPath(wt), rig.Calls());
        Assert.Equal("FIX-INPUT", rig.ClaudeStdin);                               // on stdin: it never reads stangent's folder
        // Its plan is written where the step wants it, and the usage handed to check has the rounds and the settings.
        Assert.Contains("\"done\":true", File.ReadAllText(Path.Combine(rig.Work, ".stangent/fix/K-1/work/output.json")));
        var usage = File.ReadAllText(Path.Combine(rig.Dir, "usage"));
        Assert.Contains("\"rounds\":1", usage);
        Assert.Contains("\"agent\":\"stangent-fixer\"", usage);
        Assert.Single(Directory.GetFiles(Path.Combine(rig.Work, ".stangent/fix/K-1/transcripts"), "fixer-*.jsonl"));
        Assert.Contains(rig.StangentCalls(), c => c == "stangent fix report K-1");
    }

    string Review(string status) => new System.Text.Json.Nodes.JsonObject
    {
        ["ok"] = true,
        ["result"] = new System.Text.Json.Nodes.JsonObject
        {
            ["key"] = "K-1", ["status"] = status,
            ["next"] = new System.Text.Json.Nodes.JsonObject
            {
                ["action"] = "review", ["agent"] = "stangent-skill-reviewer", ["schema"] = "skill-reviewer-output.v1.json",
                ["input"] = ".stangent/fix/K-1/standards/input.md", ["output"] = ".stangent/fix/K-1/standards/output.json",
                ["limits"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["cwd"] = wt, ["tools"] = "Read,Grep,Glob",
                    ["allowedTools"] = new System.Text.Json.Nodes.JsonArray($"Read(/{wt}/**)"),
                    ["disallowedTools"] = new System.Text.Json.Nodes.JsonArray($"Read(/{wt}/.stangent/**)"),
                    ["permissionMode"] = "dontAsk", ["maxTurns"] = 20, ["maxBudgetUsd"] = 0.3,
                },
            },
        },
    }.ToJsonString();

    [Fact]
    public void D446_after_green_the_reviewer_runs_read_only_as_measured_and_a_rule_break_sends_the_fixer_back()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Put(".stangent/fix/K-1/standards/input.md", "REVIEW-INPUT");
        Steps($$"""
            "fix check K-1 --usage "*) n=$(cat "$FAKE_DIR/n" 2>/dev/null || echo 0); echo $((n + 1)) >"$FAKE_DIR/n"
              echo '{{Review("review")}}' ;;
            "fix standards K-1 --usage "*) m=$(cat "$FAKE_DIR/m" 2>/dev/null || echo 0); echo $((m + 1)) >"$FAKE_DIR/m"
              cp "$5" "$FAKE_DIR/review-usage-$m"
              if [ "$m" = 0 ]; then echo '{{Step("retry", "run", 0.4)}}'; else echo '{{Step("fixed", "none")}}'; fi ;;
            """);
        var result = rig.Run(Script, "--model", "m2", "--effort", "high", "K-1");

        Assert.Equal(0, result.Exit);
        Assert.Contains("review\tK-1\tcheck", result.Out);
        Assert.Contains("retry\tK-1\tstandards", result.Out);   // a kept rule break: the fixer's one retry
        Assert.Contains("fixed\tK-1\tstandards", result.Out);
        Assert.EndsWith("fixed\tK-1\tfix\n", result.Out);
        var calls = rig.ClaudeCalls();
        Assert.Equal(4, calls.Count);   // fixer, reviewer, fixer, reviewer
        var reviewer = calls[1];
        Assert.Contains("--model claude-sonnet-5-5 --effort medium", reviewer);   // as D445 measured it, not the fixer's flags
        Assert.Contains("--model m2 --effort high", calls[0]);
        Assert.Contains("--tools Read,Grep,Glob", reviewer);
        Assert.Contains("--max-turns 20 --max-budget-usd 0.3", reviewer);
        Assert.Contains($"--disallowedTools Read(/{wt}/.stangent/**)", reviewer);
        Assert.Contains("read-only-hook.sh", reviewer);
        Assert.Contains("stangent-skill-reviewer", reviewer);
        Assert.Contains("--max-budget-usd 0.4", calls[2]);
        Assert.Contains("REVIEW-INPUT", rig.ClaudeStdin);
        Assert.Contains("\"agent\":\"stangent-skill-reviewer\"", File.ReadAllText(Path.Combine(rig.Dir, "review-usage-0")));
        Assert.Contains("\"model\":\"claude-sonnet-5-5\"", File.ReadAllText(Path.Combine(rig.Dir, "review-usage-0")));
        Assert.Contains("\"done\":true", File.ReadAllText(Path.Combine(rig.Work, ".stangent/fix/K-1/standards/output.json")));
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(rig.Work, ".stangent/fix/K-1/transcripts"), "reviewer-*.jsonl"));   // named by the second
    }

    [Fact]
    public void D446_a_reviewer_call_that_fails_is_recorded_not_checked_and_the_batch_goes_on()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Put(".stangent/fix/K-1/standards/input.md", "REVIEW-INPUT");
        // The fixer's call succeeds; from then on Claude Code fails (an outage).
        Steps($$"""
            "fix check K-1 --usage "*) echo '{"type":"result","is_error":true,"subtype":"error_during_execution","result":"not logged in"}' >"$FAKE_DIR/claude-answer"
              echo '{{Review("review")}}' ;;
            "fix standards K-1 --usage "*) cp "$5" "$FAKE_DIR/review-usage"; echo '{{Step("fixed", "none")}}' ;;
            """);
        var result = rig.Run(Script, "K-1");
        Assert.Equal(0, result.Exit);
        Assert.Contains("error\tK-1\tstandards\tnot logged in", result.Err);
        Assert.Contains("fixed\tK-1\tstandards", result.Out);
        Assert.EndsWith("fixed\tK-1\tfix\n", result.Out);
        Assert.Contains("\"is_error\":true", File.ReadAllText(Path.Combine(rig.Dir, "review-usage")));
    }

    [Fact]
    public void A_failed_check_gets_one_retry_and_the_context_and_model_can_be_chosen()
    {
        if (OperatingSystem.IsWindows()) return;
        Steps($$"""
            "fix check K-1 --usage "*) n=$(cat "$FAKE_DIR/n" 2>/dev/null || echo 0); echo $((n + 1)) >"$FAKE_DIR/n"
              if [ "$n" = 0 ]; then echo '{{Step("retry", "run", 0.4)}}'; else echo '{{Step("check-failed", "none")}}'; fi ;;
            """, "check-failed");
        var result = rig.Run(Script, "--context", "ticket", "--model", "m2", "--effort", "high", "K-1");

        Assert.Equal(1, result.Exit);   // a ticket that isn't fixed is a failure the batch reports
        Assert.Contains("retry\tK-1\tcheck", result.Out);
        Assert.Contains("check-failed\tK-1\tfix", result.Out);
        var calls = rig.ClaudeCalls();
        Assert.Equal(2, calls.Count);
        Assert.Contains("--max-budget-usd 0.6", calls[0]);
        Assert.Contains("--max-budget-usd 0.4", calls[1]);   // the retry's cap is what check said is left
        Assert.All(calls, c => Assert.Contains("--model m2 --effort high", c));
    }

    [Fact]
    public void No_failing_test_stops_before_any_call_and_still_writes_the_report()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Stangent("""
            "fix start K-1") echo '{"ok":false,"error":{"code":"no_failing_test","message":"no proof"}}' ;;
            "fix report K-1") echo '{"ok":true,"result":{"stop":{"reason":"no-failing-test"}}}' ;;
            """);
        var result = rig.Run(Script, "K-1");
        Assert.Equal(1, result.Exit);
        Assert.Contains("no_failing_test\tK-1\tstart", result.Out);
        Assert.Empty(rig.ClaudeCalls());
        Assert.Contains(rig.StangentCalls(), c => c == "stangent fix report K-1");
    }

    [Fact]
    public void With_no_cap_chosen_nothing_is_paid()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Env["STANGENT_MAX_COST"] = "";
        Steps("");
        var result = rig.Run(Script, "K-1");
        Assert.Equal(2, result.Exit);
        Assert.Empty(rig.ClaudeCalls());
    }

    [Fact]
    public void A_call_whose_cap_isnt_left_doesnt_start()
    {
        if (OperatingSystem.IsWindows()) return;
        Steps("");
        var result = rig.Run(Script, "--max-cost", "0.5", "K-1");
        Assert.Equal(5, result.Exit);
        Assert.Contains("stopped\tK-1", result.Out);
        Assert.Empty(rig.ClaudeCalls());
    }

    // G.1 (D684–D686): the limits' packages restored first, the sandbox merged into the settings, only the named variables.
    [Fact]
    public void An_agent_that_runs_code_gets_its_packages_first_the_sandbox_and_only_the_named_variables()
    {
        if (OperatingSystem.IsWindows()) return;
        var limited = Step("prepared", "run", limits: l =>
        {
            l["env"] = new System.Text.Json.Nodes.JsonObject { ["names"] = new System.Text.Json.Nodes.JsonArray("PATH", "HOME", "FAKE_LOG", "FAKE_DIR", "KEEP_ME"), ["prefixes"] = new System.Text.Json.Nodes.JsonArray("KEEPS_") };
            l["sandbox"] = System.Text.Json.Nodes.JsonNode.Parse("""{"available":true,"settings":{"sandbox":{"enabled":true,"network":{"allowedDomains":[]}}}}""");
            l["restore"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["dir"] = rig.Work, ["command"] = "echo restored >restored.txt" });
        });
        rig.Stangent($"""
            "fix start K-1") echo '{Started}' ;;
            "fix prepare K-1 --context files") echo '{limited}' ;;
            "fix check K-1 --usage "*) echo '{Step("fixed", "none")}' ;;
            "fix report K-1") echo '{Report("fixed")}' ;;
            """);
        rig.Env["KEEP_ME"] = "1";
        rig.Env["KEEPS_TOO"] = "2";
        rig.Env["DROP_ME"] = "secret";

        var result = rig.Run(Script, "K-1");

        Assert.Equal(0, result.Exit);
        Assert.True(File.Exists(Path.Combine(rig.Work, "restored.txt")));
        var claude = Assert.Single(rig.ClaudeCalls());
        Assert.Contains("--settings {\"autoMemoryEnabled\":false,\"sandbox\":{\"enabled\":true,\"network\":{\"allowedDomains\":[]}}}", claude);
        Assert.Contains("KEEP_ME=1", rig.ClaudeEnv);
        Assert.Contains("KEEPS_TOO=2", rig.ClaudeEnv);
        Assert.DoesNotContain("DROP_ME", rig.ClaudeEnv);
    }

    // D686: the run's report lists what was passed: the driver records the names beside the run, never a value.
    [Fact]
    public void The_driver_records_the_passed_variables_by_name_beside_the_run_for_its_report()
    {
        if (OperatingSystem.IsWindows()) return;
        var limited = Step("prepared", "run", limits: l =>
        {
            l["env"] = System.Text.Json.Nodes.JsonNode.Parse("""
                {"names":["FAKE_DIR","FAKE_LOG","HOME","KEEP_ME","PATH","ZZ_ABSENT_LAST"],"prefixes":[],"hiddenFromCommands":[],"fromSettings":[],
                 "readByCode":[{"name":"KEEP_ME","where":"src/App/Db.cs:12"}],"unnamedReads":["src/App/Env.cs:3"]}
                """);
            l["sandbox"] = System.Text.Json.Nodes.JsonNode.Parse("""{"available":false,"why":"no sandbox: test"}""");
        });
        rig.Stangent($"""
            "fix start K-1") echo '{Started}' ;;
            "fix prepare K-1 --context files") echo '{limited}' ;;
            "fix check K-1 --usage "*) echo '{Step("fixed", "none")}' ;;
            "fix report K-1") echo '{Report("fixed")}' ;;
            """);
        rig.Env["KEEP_ME"] = "s3cret-value";

        var result = rig.Run(Script, "K-1");

        Assert.True(result.Exit == 0, result.Err);
        var record = File.ReadAllText(Path.Combine(rig.Work, ".stangent/fix/K-1", AgentEnv.RecordFile));
        Assert.DoesNotContain("s3cret-value", record);
        var json = System.Text.Json.Nodes.JsonNode.Parse(record)!;
        var passed = json["passed"]!.AsArray().Select(n => (string)n!).ToList();
        Assert.Contains("KEEP_ME", passed);
        Assert.Contains("PATH", passed);
        Assert.DoesNotContain("ZZ_ABSENT_LAST", passed);   // named last and not set here: nothing passed, and the run goes on
        Assert.Equal(1, (int)json["unnamedReads"]!);
        Assert.False((bool)json["sandbox"]!);
    }

    // AU.3 (D698): every run gets an id, a start line and an end line in .stangent/runs.jsonl, and its commands get the id.
    [Fact]
    public void A_run_logs_a_start_and_an_end_line_and_its_commands_get_the_run_id()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Stangent($"""
            "fix start K-1") echo '{Started}' ;;
            "fix prepare K-1 --context files") echo '{Step("prepared", "run")}' ;;
            "fix check K-1 --usage "*) echo '{Step("fixed", "none")}' ;;
            "fix report K-1") printf '%s' "$STANGENT_RUN_ID" >"$FAKE_DIR/run-id"; echo '{Report("fixed")}' ;;
            """);
        rig.Put(".stangent/tickets/K-1/pulls/log.jsonl", "{\"at\":\"2026-12-03T10:02:00Z\",\"version\":\"a1f3a1f3a1f3a1f3\"}\n");

        var result = rig.Run(Script, "--max-cost", "3", "K-1");

        Assert.True(result.Exit == 0, result.Err);
        var lines = File.ReadAllLines(Path.Combine(rig.Work, ".stangent/runs.jsonl")).Select(l => System.Text.Json.Nodes.JsonNode.Parse(l)!).ToList();
        Assert.Equal(2, lines.Count);
        var (start, end) = (lines[0], lines[1]);
        var id = (string)start["run"]!;
        Assert.Matches(@"^\d{8}T\d{6}Z-[0-9a-f]{4}$", id);
        Assert.Equal(id, File.ReadAllText(Path.Combine(rig.Dir, "run-id")));
        Assert.Equal("start", (string?)start["event"]);
        Assert.Equal("fix", (string?)start["kind"]);
        Assert.Contains("K-1", start["args"]!.AsArray().Select(a => (string?)a));
        Assert.Equal(3.0, (double)start["cap"]!);
        Assert.Matches("^[0-9a-f]{40}$", (string?)start["stangent"]);   // these scripts run from a git checkout
        Assert.Equal("end", (string?)end["event"]);
        Assert.Equal(id, (string?)end["run"]);
        Assert.Equal(0, (int)end["exit"]!);
        Assert.Null(end["stop"]);
        Assert.Equal("a1f3a1f3a1f3a1f3", (string?)end["ticketVersions"]!["K-1"]);
        Assert.Empty(end["hookRefusals"]!.AsArray());   // AU.9: none refused in this run
    }

    [Fact]
    public void Starting_the_run_log_says_nothing_about_a_refusals_file_no_hook_has_written()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Stangent($"""
            "fix start K-1") echo '{Started}' ;;
            "fix prepare K-1 --context files") echo '{Step("prepared", "run")}' ;;
            "fix check K-1 --usage "*) echo '{Step("fixed", "none")}' ;;
            "fix report K-1") echo '{Report("fixed")}' ;;
            """);

        var result = rig.Run(Script, "--max-cost", "3", "K-1");

        Assert.True(result.Exit == 0, result.Err);
        Assert.DoesNotContain("refusals", result.Err);
    }

    [Fact]
    public void A_run_inside_another_keeps_its_id_and_logs_nothing_of_its_own()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Stangent($"""
            "fix start K-1") echo '{Started}' ;;
            "fix prepare K-1 --context files") echo '{Step("prepared", "run")}' ;;
            "fix check K-1 --usage "*) echo '{Step("fixed", "none")}' ;;
            "fix report K-1") printf '%s' "$STANGENT_RUN_ID" >"$FAKE_DIR/run-id"; echo '{Report("fixed")}' ;;
            """);
        rig.Env["STANGENT_RUN_ID"] = "20261212T000000Z-0001";

        var result = rig.Run(Script, "--max-cost", "3", "K-1");

        Assert.True(result.Exit == 0, result.Err);
        Assert.Equal("20261212T000000Z-0001", File.ReadAllText(Path.Combine(rig.Dir, "run-id")));
        Assert.False(File.Exists(Path.Combine(rig.Work, ".stangent/runs.jsonl")));
    }

    [Fact]
    public void Without_a_sandbox_the_agent_runs_and_a_warning_says_what_is_lost()
    {
        if (OperatingSystem.IsWindows()) return;
        var limited = Step("prepared", "run", limits: l =>
            l["sandbox"] = System.Text.Json.Nodes.JsonNode.Parse("""{"available":false,"why":"no sandbox on native Windows"}"""));
        rig.Stangent($"""
            "fix start K-1") echo '{Started}' ;;
            "fix prepare K-1 --context files") echo '{limited}' ;;
            "fix check K-1 --usage "*) echo '{Step("fixed", "none")}' ;;
            "fix report K-1") echo '{Report("fixed")}' ;;
            """);

        var result = rig.Run(Script, "K-1");

        Assert.Equal(0, result.Exit);
        Assert.Contains("warning\tsandbox\tno sandbox on native Windows", result.Err);
        Assert.Contains("--settings {\"autoMemoryEnabled\":false} ", Assert.Single(rig.ClaudeCalls()));
    }

    [Fact]
    public void The_driver_never_pushes_or_opens_a_pull_request()
    {
        var text = File.ReadAllText(Path.Combine(DriverRig.RepoRoot, Script));
        var code = string.Join('\n', text.Split('\n').Where(l => !l.TrimStart().StartsWith('#')));
        Assert.DoesNotContain("git push", code);
        Assert.DoesNotContain("gh pr", code);
    }
}
