using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Tickets.Skills;

namespace Stangent.Core.Tests;

/// <summary>D439: <c>skills learn</c> picks folders and families from the graph at HEAD; <c>skills learn-check</c> keeps only
/// rules whose every citation matches the commit, one retry, then writes them unpinned and uncommitted. No AI.</summary>
public sealed class SkillLearnTests : IDisposable
{
    readonly TempRepo repo = new();
    string Root => repo.Root;

    public SkillLearnTests()
    {
        Git("init", "-q");
        Git("config", "user.email", "t@example.com");
        Git("config", "user.name", "t");
        Put("src/App.Core/Notify/NotifierBase.cs", "namespace App;\npublic abstract class NotifierBase\n{\n    protected string Format(Episode e) => e.Title;\n}\n");
        Put("src/App.Core/Notify/Mail.cs", "namespace App;\npublic class Mail : NotifierBase\n{\n    public string Body(Episode e) => Format(e);\n}\n");
        Put("src/App.Core/Notify/Chat.cs", "namespace App;\npublic class Chat : NotifierBase\n{\n    public string Body(Episode e) => Format(e);\n}\n");
        Put("src/App.Core/Notify/Push.cs", "namespace App;\npublic class Push : NotifierBase\n{\n    public string Body(Episode e) => Format(e);\n}\n");
        Put("src/App.Core.Test/Notify/FakeNotifier.cs", "namespace App;\npublic class FakeNotifier : NotifierBase { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "code");
        SaveGraph(Head());
    }

    public void Dispose() => repo.Dispose();

    void Put(string rel, string text)
    {
        var path = Path.Combine(Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    string Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return output;
    }

    string Head() => Git("rev-parse", "HEAD").Trim();

    static CodeGraph Graph(string commit)
    {
        var graph = new CodeGraph { Commit = commit };
        var f = new ProjectFragment { ProjectId = "app", Fingerprint = "x" };
        Node Type(string name, string file, int line, bool test = false) => new($"T:App.{name}", NodeKind.Type, $"App.{name}", "app", file, line, line + 3, test);
        var b = Type("NotifierBase", "src/App.Core/Notify/NotifierBase.cs", 2);
        f.Nodes.Add(b);
        foreach (var (name, file) in new[] { ("Mail", "Mail.cs"), ("Chat", "Chat.cs"), ("Push", "Push.cs") })
        {
            var n = Type(name, $"src/App.Core/Notify/{file}", 2);
            f.Nodes.Add(n);
            f.Edges.Add(new Edge(n.Id, b.Id, EdgeKind.Inherits, Label.Certain));
            f.Nodes.Add(new Node($"F:{file}", NodeKind.File, file, "app", $"src/App.Core/Notify/{file}"));
        }
        var fake = Type("FakeNotifier", "src/App.Core.Test/Notify/FakeNotifier.cs", 2);
        f.Nodes.Add(fake);
        f.Edges.Add(new Edge(fake.Id, b.Id, EdgeKind.Inherits, Label.Certain));
        graph.Fragments["app"] = f;
        return graph;
    }

    void SaveGraph(string commit)
    {
        Directory.CreateDirectory(Path.Combine(Root, ".stangent"));
        GraphStore.Save(Graph(commit), GraphStore.PathFor(repo.Repo));
    }

    static JsonObject Rule(string text, params (string At, string Quote)[] cites) => new()
    {
        ["rule"] = text,
        ["cites"] = new JsonArray([.. cites.Select(c => (JsonNode)new JsonObject { ["at"] = c.At, ["quote"] = c.Quote })]),
    };

    void Answer(params JsonObject[] rules) => File.WriteAllText(Path.Combine(SkillLearn.RunDir(Root), "output.json"), new JsonObject
    {
        ["skills"] = new JsonArray(new JsonObject
        {
            ["folder"] = "notifications",
            ["description"] = "Use when changing src/App.Core/Notify/: how notifiers format episodes",
            ["rules"] = new JsonArray([.. rules.Select(r => r.DeepClone())]),
        }),
    }.ToJsonString());

    static readonly JsonObject Good = Rule("Every notifier builds its body through NotifierBase.Format; a formatting fix goes there, not in one notifier.",
        ("src/App.Core/Notify/Mail.cs", "").With(4, "public string Body(Episode e) => Format(e);"),
        ("src/App.Core/Notify/Chat.cs", "").With(4, "    public string Body(Episode e)   => Format(e);"));

    [Fact]
    public void Learn_lists_a_family_without_its_test_members_and_counts_without_a_cost_choice()
    {
        var (result, step) = SkillLearn.Run(repo.Repo, null);
        Assert.Null(step);
        Assert.Equal(1, (int)result["families"]!);
        Assert.Contains("skills-learn-run.sh --max-cost", (string)result["next"]!);

        var (areas, _, _) = SkillLearn.Pick(Graph(Head()));
        var family = Assert.Single(Assert.Single(areas).Families);
        Assert.Equal("NotifierBase", family.Base);
        Assert.Equal(["Chat", "Mail", "Push"], family.Members.Select(m => m.Name));   // FakeNotifier sits in a test project
        Assert.Equal("src/App.Core/Notify", areas[0].Folder);
    }

    [Fact]
    public void Learn_refuses_a_graph_that_is_not_from_HEAD()
    {
        Put("src/App.Core/Notify/Extra.cs", "namespace App;\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "more");
        Assert.Equal("graph_stale", Assert.Throws<StangentException>(() => SkillLearn.Run(repo.Repo, "1")).Code);
    }

    [Fact]
    public void A_rule_with_a_wrong_citation_is_retried_once_then_dropped_and_the_good_one_is_written_unpinned()
    {
        var (_, step) = SkillLearn.Run(repo.Repo, "1");
        Assert.Equal("learn", step!.Action);
        Assert.Contains("NotifierBase", File.ReadAllText(Path.Combine(SkillLearn.RunDir(Root), "input.md")));
        Assert.DoesNotContain("FakeNotifier", File.ReadAllText(Path.Combine(SkillLearn.RunDir(Root), "input.md")));
        var bad = Rule("Notifiers never throw.",
            ("src/App.Core/Notify/Mail.cs", "").With(3, "public string Body(Episode e) => Format(e);"),   // one line off
            ("src/App.Core/Notify/Gone.cs", "").With(1, "namespace App;"));

        Answer(Good, bad);
        var (first, retry) = SkillLearn.Check(repo.Repo, null);
        Assert.Equal("retry", retry.Status);
        var problems = first["problems"]!.AsArray().Select(p => (string)p!).ToList();
        Assert.Contains(problems, p => p.Contains("line 3 doesn't hold the quote; line 4 does", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("no file src/App.Core/Notify/Gone.cs", StringComparison.Ordinal));
        Assert.False(Directory.Exists(Path.Combine(Root, ".claude/skills/notifications")));   // nothing written before the last check

        Answer(Good, bad);   // the retry repeats the mistake
        var (final, done) = SkillLearn.Check(repo.Repo, null);
        Assert.Equal("checked", done.Status);
        Assert.Equal(1, (int)final["rules"]!);
        Assert.Contains(final["dropped"]!.AsArray(), d => ((string)d!).StartsWith("notifications rule 2", StringComparison.Ordinal));
        var file = File.ReadAllText(Path.Combine(Root, ".claude/skills/notifications/SKILL.md"));
        Assert.Contains("NotifierBase.Format", file);
        Assert.DoesNotContain("never throw", file);
        Assert.Contains("`src/App.Core/Notify/Mail.cs:4`", file);
        Assert.Equal("Use when changing src/App.Core/Notify/: how notifiers format episodes", ProjectInstructions.Parse(file).Description);
        Assert.False(File.Exists(Path.Combine(Root, ".claude/skills/notifications", ProjectInstructions.PinFile)));   // plain, so agents get it (D437)
        Assert.Equal("", Git("ls-files", "--", ".claude").Trim());   // written, never committed: committing is the confirmation (D430)
    }

    [Fact]
    public void A_rule_citing_one_place_twice_fails_and_an_existing_skill_folder_is_never_written_over()
    {
        SkillLearn.Run(repo.Repo, "1");
        Put(".claude/skills/notifications/SKILL.md", "---\ndescription: mine\n---\n");
        Answer(Rule("One place only.",
            ("src/App.Core/Notify/Mail.cs", "").With(4, "public string Body(Episode e)"),
            ("src/App.Core/Notify/Mail.cs", "").With(4, "public string Body(Episode e)")));
        var (result, _) = SkillLearn.Check(repo.Repo, null);
        var problems = result["problems"]!.AsArray().Select(p => (string)p!).ToList();
        Assert.Contains(problems, p => p.Contains("exists already", StringComparison.Ordinal));
        Assert.Equal("---\ndescription: mine\n---\n", File.ReadAllText(Path.Combine(Root, ".claude/skills/notifications/SKILL.md")));
        var reader = new SkillLearn.LineReader(Root, Head());
        Assert.Contains(SkillLearn.RuleProblems("x", [("src/App.Core/Notify/Mail.cs:4", "public string Body"), ("src/App.Core/Notify/Mail.cs:4", "public string Body")], reader),
            p => p.Contains("1 distinct lines", StringComparison.Ordinal));
        Assert.Contains("quote at least", reader.CiteProblem("src/App.Core/Notify/Mail.cs:4", "Body"));
        Assert.Equal("not a path in the repo", reader.CiteProblem("../secret.txt:1", "anything at all here"));
    }
}

static class CiteExtensions
{
    /// <summary><c>("path", "").With(4, "quote")</c> → <c>("path:4", "quote")</c>, to keep the tests' citations readable.</summary>
    public static (string At, string Quote) With(this (string Path, string _) c, int line, string quote) => ($"{c.Path}:{line}", quote);
}
