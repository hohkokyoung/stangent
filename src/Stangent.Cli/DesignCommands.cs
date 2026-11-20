using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Tickets.Design;
using Stangent.Tickets.Proof;

/// <summary><c>stangent design …</c> (D429): the target app's design system, pulled from its own CSS by code, confirmed by a developer.</summary>
static class DesignCommands
{
    public static void Add(RootCommand root)
    {
        var design = new Command("design", "The app's design system (D429): DESIGN.md and its own token files in git, a generated page to show them.");
        root.Subcommands.Add(design);

        var scan = new Command("scan", "List every colour and length the app's style files hard-code, with counts and file:line; near-identical ones grouped, the most-used proposed, each matched to a token. Writes .stangent/design/scan.json and scan.md.");
        scan.SetAction(pr => Cli.Run(pr, "design scan", ctx =>
        {
            var (files, tokens, result) = Scan(ctx.Repo.Root);
            return new JsonObject
            {
                ["tokenFiles"] = new JsonArray([.. files.Select(f => (JsonNode)f)]), ["tokens"] = tokens.Tokens.Count,
                ["styleFiles"] = result.Files.Count, ["groups"] = result.Groups.Count,
                ["legacyCandidates"] = result.Groups.Sum(g => g.Rest.Count()),
                ["problems"] = new JsonArray([.. tokens.Problems.Select(p => (JsonNode)p)]),
                ["files"] = new JsonObject { ["json"] = ".stangent/design/scan.json", ["md"] = ".stangent/design/scan.md" },
            };
        }));
        design.Subcommands.Add(scan);

        var init = new Command("init", "Draft DESIGN.md from the app's own CSS: its token files found, its tokens listed light and dark, the hard-coded values grouped, the near-identical ones proposed as legacy. Never overwrites one; the developer reads, edits and commits it.");
        init.SetAction(pr => Cli.Run(pr, "design init", ctx =>
        {
            var (files, tokens, result) = Scan(ctx.Repo.Root);
            var written = DesignInit.Write(ctx.Repo.Root, DesignInit.Draft(ctx.Repo.Root, files, tokens, result));
            return new JsonObject
            {
                ["written"] = written, ["tokenFiles"] = new JsonArray([.. files.Select(f => (JsonNode)f)]), ["tokens"] = tokens.Tokens.Count,
                ["legacy"] = result.Groups.Sum(g => g.Rest.Count()),
                ["next"] = "Read DESIGN.md, fix the token files and legacy list in its front matter, write the rules ('when to use'), then commit it (D7).",
            };
        }));
        design.Subcommands.Add(init);

        var screens = new Option<bool>("--screens") { Description = "Also start the app (tickets.app) and screenshot each screen the graph knows, light and dark." };
        var page = new Command("page", "Generate .stangent/design/index.html from DESIGN.md and the token files: swatches with contrast, type, spacing, radii, the hard-coded values, and with --screens each screen light and dark. Never committed.") { screens };
        page.SetAction(pr => Cli.Run(pr, "design page", ctx =>
        {
            var root = ctx.Repo.Root;
            var doc = DesignDoc.LoadOrFail(root);
            var tokens = DesignTokens.Read(root, doc.Front.Tokens);
            var result = DesignScan.Run(root, doc.Front.Tokens, tokens);
            List<DesignPage.Shot>? shots = null;
            string? note = null;
            if (pr.GetValue(screens))
            {
                var graph = GraphStore.Load(GraphStore.PathFor(ctx.Repo));
                var routes = DesignPage.Routes(graph);
                if (routes.Count == 0) note = "No screens: the code graph has no page with a plain route (run `stangent graph build`).";
                else shots = TicketCommands.Async(() => DesignPage.ScreensAsync(ctx.Repo, routes, tokens.DarkSelector, new ShellRunner(), CancellationToken.None));
            }
            var dir = DesignPage.Dir(root);
            Directory.CreateDirectory(dir);
            var html = Path.Combine(dir, "index.html");
            File.WriteAllText(html, DesignPage.Html(doc, tokens, result, shots, note));
            return new JsonObject
            {
                ["page"] = Path.GetRelativePath(root, html), ["tokens"] = tokens.Tokens.Count, ["darkSelector"] = tokens.DarkSelector,
                ["screens"] = shots is null ? null : shots.Count(s => s.File is not null), ["screensFailed"] = shots?.Count(s => s.File is null),
                ["problems"] = new JsonArray([.. tokens.Problems.Select(p => (JsonNode)p)]),
            };
        }));
        design.Subcommands.Add(page);
    }

    /// <summary>DESIGN.md's token files when it exists, else the ones code finds; the tokens; the scan, saved for the developer.</summary>
    static (List<string> Files, DesignTokens.Parsed Tokens, DesignScan.Result Result) Scan(string root)
    {
        var files = DesignDoc.Load(root)?.Front.Tokens is { Count: > 0 } named ? named : DesignInit.FindTokenFiles(root);
        var tokens = DesignTokens.Read(root, files);
        var result = DesignScan.Run(root, files, tokens);
        var dir = DesignPage.Dir(root);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "scan.json"), DesignScan.Json(result).ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(Path.Combine(dir, "scan.md"), DesignScan.Markdown(result, int.MaxValue));
        return (files, tokens, result);
    }
}
