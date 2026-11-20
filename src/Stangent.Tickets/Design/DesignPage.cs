using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Design;

/// <summary>
/// D429 (2), (5): the page that shows the design system, generated from <c>DESIGN.md</c>'s token files and never committed
/// (D7, D25). Always the tokens (swatches light and dark with WCAG contrast, the type ramp, spacing and radius scales);
/// screenshots of each screen light and dark when <c>tickets.app</c> can start the app (the same build, start and seed
/// as Playwright proofs). One self-contained HTML file in <c>.stangent/design/</c>, screenshots beside it.
/// </summary>
public static class DesignPage
{
    public static string Dir(string root) => Path.Combine(root, ".stangent", "design");

    public sealed record Shot(string Route, string Mode, string? File, string? Error);

    /// <summary>Screens: the graph's pages with a plain route (no <c>:param</c>), at most <paramref name="max"/>.</summary>
    public static List<string> Routes(CodeGraph? graph, int max = 40) =>
        graph is null ? [] : [.. graph.AllNodes.Where(n => n.Kind == NodeKind.Page && n.Name.StartsWith('/') && !n.Name.Contains(':') && !n.Name.Contains('*'))
            .Select(n => n.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(max)];

    /// <summary>Starts the app as a proof does and screenshots each route light and dark, through the repo's own Playwright.</summary>
    public static async Task<List<Shot>> ScreensAsync(StangentRepo repo, List<string> routes, string? darkSelector, ICommandRunner runner, CancellationToken ct)
    {
        var app = repo.Config.Tickets.App
            ?? throw new StangentException("no_app", "tickets.app isn't set: stangent can't start the app for screenshots (D76). The page shows the tokens only.", ExitCodes.Usage);
        var dir = Dir(repo.Root);
        var shots = Path.Combine(dir, "shots");
        if (Directory.Exists(shots)) Directory.Delete(shots, recursive: true);
        Directory.CreateDirectory(shots);
        var script = Path.Combine(dir, "shots.cjs");
        File.WriteAllText(script, Script);
        var routesFile = Path.Combine(dir, "routes.json");
        File.WriteAllText(routesFile, new JsonArray([.. routes.Select(r => (JsonNode)r)]).ToJsonString());
        var pwDir = Path.GetFullPath(Path.Combine(repo.Root, app.PlaywrightDir ?? "."));
        await using (await BugProof.StartApp(repo, runner, ct))
        {
            var r = await runner.RunAsync($"node {Q(script)} {Q(pwDir)} {Q(shots)} {Q(app.Url ?? "")} {Q(darkSelector ?? "")} {Q(routesFile)}",
                pwDir, TimeSpan.FromMinutes(20), null, ct);
            var results = Path.Combine(shots, "results.json");
            if (!File.Exists(results))
                throw new StangentException("screens_failed", $"The screenshot run gave no results (exit {r.ExitCode}): {(r.Output.Length > 600 ? r.Output[^600..] : r.Output).Trim()}", ExitCodes.Failed);
            return [.. JsonNode.Parse(File.ReadAllText(results))!.AsArray().OfType<JsonObject>()
                .Select(o => new Shot((string)o["route"]!, (string)o["mode"]!, (string?)o["file"], (string?)o["error"]))];
        }
    }

    const string Script = """
        // Written by stangent design page (D429): each route light and dark, through the repo's own Playwright.
        const path = require('path');
        const fs = require('fs');
        const { createRequire } = require('module');
        const [, , pwDir, out, base, darkSel, routesFile] = process.argv;
        const req = createRequire(path.join(pwDir, 'package.json'));
        let pw;
        try { pw = req('@playwright/test'); } catch { pw = req('playwright'); }
        const routes = JSON.parse(fs.readFileSync(routesFile, 'utf8'));
        // [data-theme=dark] → an attribute; .dark → a class; a media query is the browser's colour scheme alone.
        const attr = /^\[([\w-]+)=["']?([\w-]+)["']?\]$/.exec(darkSel || '');
        const cls = /^\.([\w-]+)$/.exec(darkSel || '');
        async function theme(page, mode) {
          await page.evaluate(([mode, attr, cls]) => {
            const el = document.documentElement;
            if (attr) { if (mode === 'dark') el.setAttribute(attr[1], attr[2]); else el.removeAttribute(attr[1]); }
            if (cls) el.classList.toggle(cls[1], mode === 'dark');
          }, [mode, attr, cls]);
        }
        (async () => {
          const browser = await pw.chromium.launch();
          const results = [];
          for (const mode of ['light', 'dark']) {
            const ctx = await browser.newContext({ colorScheme: mode, viewport: { width: 1280, height: 800 }, baseURL: base });
            const page = await ctx.newPage();
            for (const r of routes) {
              const file = mode + '-' + (r.replace(/[^\w]+/g, '_').replace(/^_|_$/g, '') || 'home') + '.png';
              try {
                await page.goto(r, { waitUntil: 'networkidle', timeout: 30000 });
                await theme(page, mode);
                await page.waitForTimeout(400);
                await page.screenshot({ path: path.join(out, file) });
                results.push({ route: r, mode, file });
              } catch (e) {
                results.push({ route: r, mode, file: null, error: String(e && e.message || e).split('\n')[0] });
              }
            }
            await ctx.close();
          }
          await browser.close();
          fs.writeFileSync(path.join(out, 'results.json'), JSON.stringify(results));
        })().catch((e) => { console.error(e); process.exit(1); });
        """;

    static string Q(string s) => "'" + s.Replace("'", "'\\''") + "'";

    public static string Html(DesignDoc.Doc doc, DesignTokens.Parsed tokens, DesignScan.Result scan, List<Shot>? shots, string? shotsNote)
    {
        string E(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.Append("<title>Design system</title><style>");
        sb.Append("""
            :root{--bg:#fafafa;--fg:#1d1d1f;--muted:#6b6b70;--line:#e3e3e6;--card:#fff}
            @media (prefers-color-scheme:dark){:root{--bg:#141416;--fg:#ececef;--muted:#9a9aa2;--line:#2c2c31;--card:#1c1c1f}}
            body{margin:0;background:var(--bg);color:var(--fg);font:14px/1.5 system-ui,-apple-system,sans-serif}
            main{max-width:1180px;margin:0 auto;padding:24px 16px 64px}
            h1{font-size:24px;margin:0 0 4px}h2{font-size:18px;margin:40px 0 12px;padding-top:8px;border-top:1px solid var(--line)}
            p.note{color:var(--muted);margin:4px 0 16px}code{font:12px ui-monospace,monospace}
            .grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(220px,1fr));gap:12px}
            .tok{background:var(--card);border:1px solid var(--line);border-radius:8px;overflow:hidden}
            .sw{display:flex;height:56px}.sw div{flex:1;display:flex;align-items:flex-end;padding:4px 6px;font:11px ui-monospace,monospace}
            .meta{padding:8px 10px}.meta b{display:block;font:600 12px ui-monospace,monospace;word-break:break-all}
            .meta span{display:block;color:var(--muted);font-size:12px}
            .ok{color:#1a7f37}.bad{color:#cf222e}
            table{border-collapse:collapse;width:100%;background:var(--card);border:1px solid var(--line)}
            td,th{border-bottom:1px solid var(--line);padding:6px 10px;text-align:left;vertical-align:middle}
            .bar{height:12px;background:var(--fg);opacity:.75;border-radius:2px}
            .shots{display:grid;grid-template-columns:1fr 1fr;gap:12px}.shots figure{margin:0}
            .shots img{width:100%;border:1px solid var(--line);border-radius:6px}.shots figcaption{color:var(--muted);font-size:12px}
            @media (max-width:640px){.shots{grid-template-columns:1fr}}
            """);
        sb.Append("</style></head><body><main>");
        sb.Append("<h1>Design system</h1>");
        sb.Append($"<p class=\"note\">Generated by <code>stangent design page</code> from <code>{E(DesignDoc.FileName)}</code> and the app's own token files ({string.Join(", ", doc.Front.Tokens.Select(t => $"<code>{E(t)}</code>"))}). Never committed: the files are the source, this is the view.</p>");
        foreach (var p in tokens.Problems) sb.Append($"<p class=\"note bad\">{E(p)}</p>");

        var byName = tokens.Tokens.GroupBy(t => t.Name).ToList();
        var white = new CssColor(1, 1, 1, 1);
        var black = new CssColor(0, 0, 0, 1);
        var colours = byName.Where(g => g.Any(t => t.Kind == "colour")).ToList();
        sb.Append($"<h2>Colours ({colours.Count})</h2><p class=\"note\">Light and dark side by side. Contrast is WCAG 2 against white and black: 4.5 is the floor for body text, 3 for large text and UI parts.</p><div class=\"grid\">");
        foreach (var g in colours)
        {
            var light = g.FirstOrDefault(t => t.Mode == DesignTokens.Light)?.Color;
            var dark = g.FirstOrDefault(t => t.Mode == DesignTokens.Dark)?.Color;
            sb.Append("<div class=\"tok\"><div class=\"sw\">");
            foreach (var (c, label) in new[] { (light, "light"), (dark, "dark") })
                if (c is { } cc) sb.Append($"<div style=\"background:{cc.Hex};color:{(CssColor.Contrast(cc, white) >= CssColor.Contrast(cc, black) ? "#fff" : "#000")}\">{label}</div>");
            sb.Append($"</div><div class=\"meta\"><b>{E(g.Key)}</b>");
            if (light is { } l) sb.Append($"<span>{E(g.First(t => t.Mode == DesignTokens.Light).Resolved)} · {Ratio(l, white)} on white · {Ratio(l, black)} on black</span>");
            if (dark is { } d) sb.Append($"<span>dark: {E(g.First(t => t.Mode == DesignTokens.Dark).Resolved)} · {Ratio(d, black)} on black</span>");
            sb.Append("</div></div>");
        }
        sb.Append("</div>");

        Scale(sb, "Type sizes", byName.Where(g => g.First().Kind == "font-size").ToList(), "font", E);
        Scale(sb, "Spacing", byName.Where(g => g.First().Kind == "spacing").ToList(), "bar", E);
        Scale(sb, "Radii", byName.Where(g => g.First().Kind == "radius").ToList(), "radius", E);
        var rest = byName.Where(g => g.First().Kind is "font" or "shadow" or "breakpoint" or "size" or "other").ToList();
        if (rest.Count > 0)
        {
            sb.Append($"<h2>Other tokens ({rest.Count})</h2><table><tr><th>token</th><th>kind</th><th>value</th><th>file</th></tr>");
            foreach (var g in rest) { var t = g.First(); sb.Append($"<tr><td><code>{E(t.Name)}</code></td><td>{t.Kind}</td><td><code>{E(t.Resolved)}</code></td><td><code>{E(t.File)}:{t.Line}</code></td></tr>"); }
            sb.Append("</table>");
        }

        var hard = scan.Groups.Where(g => g.Kind == "colour").Take(60).ToList();
        sb.Append($"<h2>Hard-coded colours in the CSS ({scan.Groups.Count(g => g.Kind == "colour")} groups)</h2><p class=\"note\">Values written as literals instead of tokens. <b>Legacy</b> (in <code>DESIGN.md</code>) may stay where they are; new code may not use them.</p>");
        sb.Append("<table><tr><th></th><th>value</th><th>uses</th><th>token</th><th>near-identical</th></tr>");
        var legacy = doc.Front.Legacy.Select(DesignDoc.Normal).ToHashSet(StringComparer.Ordinal);
        foreach (var g in hard)
        {
            var sw = CssColor.TryParse(g.Head.Text, out var c) ? $"<span style=\"display:inline-block;width:22px;height:22px;border-radius:4px;border:1px solid var(--line);background:{c.Hex}\"></span>" : "";
            sb.Append($"<tr><td>{sw}</td><td><code>{E(g.Head.Text)}</code>{(legacy.Contains(g.Head.Text) ? " <b class=\"bad\">legacy</b>" : "")}</td><td>{g.Count}</td><td>{(g.Token is { } t ? $"<code>{E(t)}</code>" : "–")}</td><td>{string.Join(", ", g.Rest.Select(m => $"<code>{E(m.Text)}</code>×{m.Count}{(legacy.Contains(m.Text) ? " <b class=\"bad\">legacy</b>" : "")}"))}</td></tr>");
        }
        sb.Append("</table>");

        sb.Append("<h2>Screens</h2>");
        if (shots is null) sb.Append($"<p class=\"note\">{E(shotsNote ?? "Not taken: run `stangent design page --screens` with tickets.app set.")}</p>");
        else
        {
            sb.Append($"<p class=\"note\">Each screen the code graph knows, light and dark, from the app started as Playwright proofs start it. {shots.Count(s => s.File is null)} could not be taken.</p><div class=\"shots\">");
            foreach (var route in shots.Select(s => s.Route).Distinct())
                foreach (var mode in new[] { DesignTokens.Light, DesignTokens.Dark })
                {
                    var s = shots.FirstOrDefault(x => x.Route == route && x.Mode == mode);
                    sb.Append(s?.File is { } f
                        ? $"<figure><img loading=\"lazy\" src=\"shots/{E(f)}\" alt=\"{E(route)} in {mode} mode\"><figcaption><code>{E(route)}</code> · {mode}</figcaption></figure>"
                        : $"<figure><figcaption><code>{E(route)}</code> · {mode}: <span class=\"bad\">{E(s?.Error ?? "not taken")}</span></figcaption></figure>");
                }
            sb.Append("</div>");
        }
        sb.Append("</main></body></html>\n");
        return sb.ToString();
    }

    static string Ratio(CssColor c, CssColor on)
    {
        var r = CssColor.Contrast(c, on);
        return $"<span class=\"{(r >= 4.5 ? "ok" : r >= 3 ? "" : "bad")}\" style=\"display:inline\">{r:0.0}</span>";
    }

    static void Scale(StringBuilder sb, string title, List<IGrouping<string, DesignTokens.Token>> list, string how, Func<string, string> E)
    {
        if (list.Count == 0) return;
        sb.Append($"<h2>{title} ({list.Count})</h2><table>");
        foreach (var g in list.OrderBy(g => Px(g.First().Resolved)))
        {
            var t = g.First();
            var v = E(t.Resolved);
            var sample = how switch
            {
                "font" => $"<span style=\"font-size:{v}\">The quick brown fox</span>",
                "radius" => $"<span style=\"display:inline-block;width:48px;height:32px;border:2px solid var(--fg);border-radius:{v}\"></span>",
                _ => $"<div class=\"bar\" style=\"width:{v};max-width:100%\"></div>",
            };
            sb.Append($"<tr><td style=\"width:30%\"><code>{E(t.Name)}</code></td><td style=\"width:12%\"><code>{v}</code></td><td>{sample}</td></tr>");
        }
        sb.Append("</table>");
    }

    static double Px(string v)
    {
        var m = System.Text.RegularExpressions.Regex.Match(v, @"(-?\d*\.?\d+)(px|rem|em)?");
        if (!m.Success || !double.TryParse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out var n)) return double.MaxValue;
        return m.Groups[2].Value is "rem" or "em" ? n * 16 : n;
    }
}
