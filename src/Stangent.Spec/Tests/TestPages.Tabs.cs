using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Flows;
using Stangent.Spec.Fsd;
using Stangent.Spec.Pages;

namespace Stangent.Spec.Tests;

/// <summary>
/// D761: which tab of its screen a click is on, when one address shows several (Kavita's <c>/settings#theme</c>), read from the
/// inventory's pages (D676). It sorts what no FSD section fits into groups a PM can take one at a time; it is never a link.
/// </summary>
public static partial class TestPages
{
    /// <summary>One tab. <paramref name="Key"/> is its screen's id and its own address, since two tabs may share a title (Kavita
    /// has three "Metadata Controls"); <paramref name="Menu"/> the heading the app's own menu lists it under (D679).</summary>
    public sealed record TabRow(string Key, string Screen, string Title, string? Menu);

    /// <summary>What the inventory says of where code is drawn: the tab, by the line a control is on and by the part it is written
    /// in. Null in a set: also drawn somewhere that is no one tab (another screen, a shared part, two tabs).</summary>
    sealed class TabFacts
    {
        public readonly Dictionary<string, HashSet<TabRow?>> ByLine = new(O);
        public readonly Dictionary<string, HashSet<TabRow?>> ByPart = new(O);
        /// <summary>Every tab of every screen that shows several, one nothing is on included, in the order its screen has them.</summary>
        public readonly List<TabRow> All = [];

        /// <summary>The tabs a line's code is on when it is on several and nowhere else, by the part it is written in.</summary>
        public readonly Dictionary<string, IReadOnlyList<TabRow>> Several = new(O);
        /// <summary>D762: the same by the control's own line.</summary>
        public readonly Dictionary<string, IReadOnlyList<TabRow>> SeveralAt = new(O);

        public void Add(JsonObject line, TabRow? tab)
        {
            if ((string?)line["at"] is { } at) (ByLine.TryGetValue(at, out var l) ? l : ByLine[at] = []).Add(tab);
            if ((string?)line["part"] is { } part) (ByPart.TryGetValue(part, out var p) ? p : ByPart[part] = []).Add(tab);
        }
    }

    static TabFacts? ReadTabs(string root)
    {
        if (PageRun.LoadJson(Path.Combine(root, InventoryFiles.JsonFile)) is not JsonObject inventory) return null;
        var facts = new TabFacts();
        static IEnumerable<JsonObject> Objects(JsonNode? list) => (list as JsonArray ?? []).OfType<JsonObject>();
        foreach (var s in Objects(inventory["screens"]))
        {
            var id = (string?)s["id"] ?? "";
            // "Settings (/settings)": the address says nothing to a PM here.
            var screen = RouteRx().Replace((string?)s["title"] ?? "", "");
            TabRow? Row(JsonNode? page) => page is JsonObject p && (string?)p["address"] is { } address
                ? new TabRow(id + address, screen, (string?)p["title"] ?? address, (string?)p["group"]) : null;
            facts.All.AddRange(Objects(s["pages"]).Select(Row).OfType<TabRow>());
            foreach (var line in Objects(s["lines"]).Concat(Objects(s["dialogs"]).Concat(Objects(s["menus"])).SelectMany(g => Objects(g["lines"]))))
            {
                facts.Add(line, Row(line["page"]));
                if (line["onPages"] is JsonArray on && (string?)line["part"] is { } part)
                {
                    var tabs = on.Select(a => facts.All.FirstOrDefault(t => t.Key == id + (string?)a)).OfType<TabRow>().ToList();
                    facts.Several[part] = tabs;
                    if ((string?)line["at"] is { } at) facts.SeveralAt[at] = tabs;
                }
            }
        }
        foreach (var group in Objects(inventory["sharedParts"]).Concat(Objects(inventory["appFrame"]?["groups"])).Concat(Objects(inventory["notPlaced"])))
            foreach (var line in Objects(group["lines"])) facts.Add(line, null);
        return facts;
    }

    /// <summary>The one tab a click is on, or null: never a guess. The inventory lines it starts at must all be on that tab; a start
    /// the inventory lists no line for (a close button, an event that is no button) goes by its part, whose every line must be.</summary>
    static TabRow? TabOf(TabFacts facts, FlowRow f)
    {
        if (f.FlowKind != "click" || f.Starts is not { Count: > 0 } starts) return null;
        var found = new HashSet<TabRow?>();
        var missing = false;
        foreach (var at in starts)
            if (facts.ByLine.TryGetValue(at, out var tabs)) found.UnionWith(tabs);
            else missing = true;
        if (missing)
        {
            if (PartOf(facts, f.Point) is not { } part) return null;
            found.UnionWith(facts.ByPart[part]);
        }
        return found.Count == 1 ? found.Single() : null;
    }

    /// <summary>The part a function is in, as the inventory names parts: the point itself, else what is left of each dot.</summary>
    static string? PartOf(TabFacts facts, string? point)
    {
        for (var p = point; p is not null;)
        {
            if (facts.ByPart.ContainsKey(p)) return p;
            var dot = p.LastIndexOf('.');
            p = dot > p.IndexOf('#') && p.Contains('#') ? p[..dot] : null;
        }
        return null;
    }

    static (IReadOnlyDictionary<string, TabRow> Of, IReadOnlyDictionary<string, IReadOnlyList<TabRow>> Several, IReadOnlyList<TabRow> All, IReadOnlyDictionary<string, IReadOnlyList<TabRow>> Lines) TabsOf(string root, IEnumerable<FlowRow> flows)
    {
        var tabs = new Dictionary<string, TabRow>(O);
        var several = new Dictionary<string, IReadOnlyList<TabRow>>(O);
        if (ReadTabs(root) is not { } facts) return (tabs, several, [], several);
        foreach (var f in flows)
            if (TabOf(facts, f) is { } tab) tabs[f.Id] = tab;
            else if (f.FlowKind == "click" && PartOf(facts, f.Point) is { } part && facts.Several.TryGetValue(part, out var on) && on.Count > 1) several[f.Id] = on;
        return (tabs, several, facts.All, facts.SeveralAt);
    }

    /// <summary>The code lines a flow starts at: its own and each trigger's ("button click (app/a.html:21)").</summary>
    static IReadOnlyList<string> StartsOf(JsonObject? start) =>
        [.. new[] { (string?)start?["at"] }.Concat((start?["triggers"] as JsonArray ?? []).Select(t => TriggerRx().Match((string?)t ?? "") is { Success: true } m ? m.Groups["at"].Value : null))
            .OfType<string>().Distinct(O)];

    [GeneratedRegex(@"\((?<at>[^()]+:\d+)\)$")]
    private static partial Regex TriggerRx();

    [GeneratedRegex(@"\s*\(/[^()]*\)$")]
    private static partial Regex RouteRx();
}
