using System.Diagnostics;
using Stangent.Tickets.Design;
using Stangent.Tickets.Fix;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Skills;

namespace Stangent.Core.Tests;

/// <summary>D429: the design system pulled from the app's own CSS, by code. A small app in a temp git repo; nothing run.</summary>
public class DesignTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-design-").FullName;

    const string Themes = """
        :root {
          /* Surfaces */
          --paper: oklch(97% 0.010 260);
          --pageBackground: var(--paper);
          --ink: #1d1d1f;
          --accent: rgb(0, 120, 212);
          --radiusSmall: 4px;
          --smallFontSize: 13px;
          --pagePadding: 16px;
          --fontFamily: Inter, sans-serif;
          --a: 1px; --b: 2px; --c: 3px; --d: 4px
        }
        [data-theme=dark] {
          --paper: oklch(24% 0.014 260);
          --ink: #ececef;
        }
        """;

    public DesignTests()
    {
        Write("web/src/Styles/Themes/themes.css", Themes);
        Write("web/src/Styles/Variables/dimensions.ts", "export default {\n  headerHeight: 56,\n  sidebarWidth: 220, // px\n  toolbarHeight: 52,\n  gutter: 8,\n  name: 'x'\n};\n");
        Write("web/src/Page.css", ".a { color: #333; padding: 8px; }\n.b { color: #333333; margin: 8px 0; }\n.c { border-color: #333; }\n.d { color: #343434; }\n/* color: #ff0000 */\n");
        Write("web/src/Other.scss", "$x: 1px;\n.e { color: var(--ink); width: 10px; }\n");
        Git("init", "-q");
        Git("add", "-A");
        Git("commit", "-q", "-m", "app");
    }

    public void Dispose() { try { Directory.Delete(root, recursive: true); } catch (IOException) { } }

    void Write(string rel, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, rel))!);
        File.WriteAllText(Path.Combine(root, rel), text);
    }

    string Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["GIT_AUTHOR_NAME"] = psi.Environment["GIT_COMMITTER_NAME"] = "Test";
        psi.Environment["GIT_AUTHOR_EMAIL"] = psi.Environment["GIT_COMMITTER_EMAIL"] = "test@example.invalid";
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return o;
    }

    static readonly string[] TokenFiles = ["web/src/Styles/Themes/themes.css", "web/src/Styles/Variables/dimensions.ts"];

    [Fact]
    public void D429_colours_parse_and_contrast_is_wcag()
    {
        Assert.True(CssColor.TryParse("#fff", out var white));
        Assert.True(CssColor.TryParse("rgb(0 0 0)", out var black));
        Assert.Equal(21, CssColor.Contrast(white, black), 1);
        Assert.True(CssColor.TryParse("hsl(0, 100%, 50%)", out var red));
        Assert.Equal("#ff0000", red.Hex);
        Assert.True(CssColor.TryParse("oklch(62.8% 0.2577 29.23)", out var okRed));   // CSS's red in OKLCH
        Assert.True(CssColor.Distance(okRed, red) < 0.01, okRed.Hex);
        Assert.True(CssColor.TryParse("rgba(0, 0, 0, 0.5)", out var half));
        Assert.Equal(0.5, half.A, 3);
        Assert.False(CssColor.TryParse("var(--x)", out _));
    }

    [Fact]
    public void D429_tokens_are_read_from_the_apps_own_files_light_and_dark()
    {
        var t = DesignTokens.Read(root, TokenFiles);
        Assert.Empty(t.Problems);
        Assert.Equal("[data-theme=dark]", t.DarkSelector);
        Assert.Equal("#1d1d1f", t.Tokens.Single(x => x.Name == "--ink" && x.Mode == DesignTokens.Light).Resolved);
        Assert.Equal("#ececef", t.Tokens.Single(x => x.Name == "--ink" && x.Mode == DesignTokens.Dark).Resolved);
        // A token set once follows its reference into dark mode.
        Assert.Equal("oklch(24% 0.014 260)", t.Tokens.Single(x => x.Name == "--pageBackground" && x.Mode == DesignTokens.Dark).Resolved);
        Assert.Equal("colour", t.Tokens.First(x => x.Name == "--accent").Kind);
        Assert.Equal("radius", t.Tokens.First(x => x.Name == "--radiusSmall").Kind);
        Assert.Equal("font-size", t.Tokens.First(x => x.Name == "--smallFontSize").Kind);
        Assert.Equal("spacing", t.Tokens.First(x => x.Name == "--pagePadding").Kind);
        Assert.Equal("font", t.Tokens.First(x => x.Name == "--fontFamily").Kind);
        Assert.Contains(t.Tokens, x => x.Name == "--d" && x.Resolved == "4px");   // the last one, with no `;`
        Assert.Equal("56", t.Tokens.Single(x => x.Name == "headerHeight").Resolved);
        Assert.Equal("x", t.Tokens.Single(x => x.Name == "name").Resolved);
        Assert.Contains("doesn't exist", DesignTokens.Read(root, ["nope.css"]).Problems.Single());
    }

    [Fact]
    public void D432_fresh_check_a_component_named_dark_isnt_dark_mode_and_strings_dont_break_the_reader()
    {
        Write("t.css", """
            :root:not(.dark) { --bg: #fff; }
            .btn-dark { --btnBg: #212529; }
            :root { --icon: url("data:image/svg+xml;utf8,<svg>{</svg>"); --after: "a;b"; --fg: #111; }
            html.dark { --bg: #000; }
            """);
        var t = DesignTokens.Read(root, ["t.css"]);
        Assert.Equal(DesignTokens.Light, t.Tokens.Single(x => x.Name == "--bg" && x.Resolved == "#fff").Mode);
        Assert.Equal(DesignTokens.Light, t.Tokens.Single(x => x.Name == "--btnBg").Mode);
        Assert.Equal("url(\"data:image/svg+xml;utf8,<svg>{</svg>\")", t.Tokens.Single(x => x.Name == "--icon").Resolved);
        Assert.Equal("\"a;b\"", t.Tokens.Single(x => x.Name == "--after").Resolved);
        Assert.Equal(DesignTokens.Light, t.Tokens.Single(x => x.Name == "--fg").Mode);
        Assert.Equal(DesignTokens.Dark, t.Tokens.Single(x => x.Name == "--bg" && x.Resolved == "#000").Mode);
        Assert.Equal(".dark", t.DarkSelector);   // what the screenshot script can set on <html>
        Write("u.css", ":root[data-theme=\"dark\"] { --x: #000; }\n");
        Assert.Equal("[data-theme=dark]", DesignTokens.Read(root, ["u.css"]).DarkSelector);

        Assert.True(CssColor.TryParse("hsl(0.5turn 100% 50%)", out var cyan));
        Assert.Equal("#00ffff", cyan.Hex);

        File.Delete(Path.Combine(root, "web/src/Other.scss"));   // tracked, deleted, not committed
        Assert.DoesNotContain("web/src/Other.scss", DesignScan.StyleFiles(root, []));
        Assert.True(DesignScan.Vendored("src/wwwroot/lib/bootstrap/bootstrap.css"));
        Assert.True(DesignScan.Vendored("web/app.min.css"));
    }

    [Fact]
    public void D429_the_scan_groups_near_identical_colours_and_proposes_the_most_used()
    {
        var tokens = DesignTokens.Read(root, TokenFiles);
        var scan = DesignScan.Run(root, TokenFiles, tokens);
        Assert.Equal(["web/src/Other.scss", "web/src/Page.css"], scan.Files);
        var grey = scan.Groups.Single(g => g.Kind == "colour");
        Assert.Equal("#333", grey.Head.Text);
        Assert.Equal(["#333333", "#343434"], grey.Rest.Select(m => m.Text).Order().ToArray());
        Assert.Equal(4, grey.Count);
        Assert.DoesNotContain(scan.Groups, g => g.Head.Text == "#ff0000");   // in a comment
        var eight = scan.Groups.Single(g => g.Head.Text == "8px");
        Assert.Equal(2, eight.Count);
        Assert.Equal(["web/src/Page.css:1", "web/src/Page.css:2"], eight.Head.Uses.Select(u => $"{u.File}:{u.Line}"));
        Assert.Contains("| `#333` | 4 | no | `#333333` ×1, `#343434` ×1 |", DesignScan.Markdown(scan));
    }

    [Fact]
    public void D429_init_finds_the_token_files_drafts_design_md_and_never_overwrites_it()
    {
        Assert.Equal(["web/src/Styles/Themes/themes.css", "web/src/Styles/Variables/dimensions.ts"], DesignInit.FindTokenFiles(root));
        var tokens = DesignTokens.Read(root, TokenFiles);
        var draft = DesignInit.Draft(root, [.. TokenFiles], tokens, DesignScan.Run(root, TokenFiles, tokens));
        Write(DesignDoc.FileName, "");
        File.Delete(Path.Combine(root, DesignDoc.FileName));
        Assert.Equal(DesignDoc.FileName, DesignInit.Write(root, draft));
        var doc = DesignDoc.Load(root)!;
        Assert.Equal(TokenFiles, doc.Front.Tokens);
        Assert.Equal(["#333333", "#343434"], doc.Front.Legacy.Order().ToArray());
        Assert.Contains("| `--ink` | `#1d1d1f` (#1d1d1f) | `#ececef` (#ececef) | _to write_ |", doc.Body);
        Assert.Equal("design_exists", Assert.Throws<StangentException>(() => DesignInit.Write(root, draft)).Code);
        File.WriteAllText(Path.Combine(root, DesignDoc.FileName), "---\ntokens: [a\n---\n");
        Assert.Equal("invalid_design", Assert.Throws<StangentException>(() => DesignDoc.Load(root)).Code);
    }

    [Fact]
    public void D429_the_page_shows_swatches_with_contrast_and_says_when_screens_werent_taken()
    {
        Write(DesignDoc.FileName, $"---\ntokens:\n  - {TokenFiles[0]}\nlegacy:\n  - \"#343434\"\n---\n# Design system\n");
        var doc = DesignDoc.Load(root)!;
        var tokens = DesignTokens.Read(root, doc.Front.Tokens);
        var html = DesignPage.Html(doc, tokens, DesignScan.Run(root, doc.Front.Tokens, tokens), null, "No screens: test.");
        Assert.Contains("<b>--ink</b>", html);
        Assert.Contains("background:#1d1d1f", html);
        Assert.Contains("background:#ececef", html);
        Assert.Contains("on white", html);
        Assert.Contains("<code>#343434</code>×1 <b class=\"bad\">legacy</b>", html);
        Assert.Contains("No screens: test.", html);
        Assert.Contains("border-radius:4px", html);
        Assert.DoesNotContain("<script", html);
    }

    [Fact]
    public async Task D429_the_style_check_fails_a_new_use_of_a_legacy_value_and_not_an_old_one()
    {
        Write(DesignDoc.FileName, "---\ntokens: []\nlegacy:\n  - \"#343434\"\n---\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "design");
        var head = Git("rev-parse", "HEAD").Trim();
        var wt = Path.Combine(root, ".wt");
        Directory.CreateDirectory(Path.Combine(wt, "web/src"));
        File.WriteAllText(Path.Combine(wt, "web/src/Page.css"), File.ReadAllText(Path.Combine(root, "web/src/Page.css")) + ".f { color: #343434; }\n.g { color: #3434345; }\n");
        var o = await StyleCheck.RunAsync(root, wt, "", head, ["web/src/Page.css"], Path.Combine(root, ".work"), new Nothing(), CancellationToken.None);
        Assert.Equal("failed", o.Result);
        Assert.Contains("web/src/Page.css:6 design legacy", o.Summary);
        Assert.Contains("was there  web/src/Page.css:4", o.Output);

        // And the agents are pointed at DESIGN.md.
        var found = ProjectInstructions.Find(root);
        Assert.Contains(found.Skills, s => s.Path == "DESIGN.md");
        Assert.Contains("DESIGN.md", ProjectInstructions.Protected(found));
    }

    sealed class Nothing : ICommandRunner
    {
        public Task<CommandResult> RunAsync(string command, string cwd, TimeSpan timeout, IReadOnlyDictionary<string, string>? env = null, CancellationToken ct = default) =>
            Task.FromResult(new CommandResult(127, "", false, 1));

        public IRunningProcess Start(string command, string cwd, IReadOnlyDictionary<string, string>? env = null) => throw new NotSupportedException();
    }
}
