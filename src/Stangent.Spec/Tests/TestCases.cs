using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Flows;

namespace Stangent.Spec.Tests;

/// <summary>
/// Phase 5 layer 5 (D491, D507, D508), the free part: per behaviour, the items an AI words (<b>B</b> what it does, <b>H1…</b>
/// each handled case, <b>G1…</b> each guard that handles a kind without an exit) and the six edge-case kinds, each
/// <c>impossible</c>, <c>handled</c> (with the item that closes it) or <c>open</c> (with the code facts that make it possible).
/// Everything here is code reading the flow file and the lines it cites; nothing is guessed.
/// </summary>
public static partial class TestCases
{
    /// <summary>D508 (2): the kinds' fixed numbers, so an answer means the same kind on every flow.</summary>
    public static readonly IReadOnlyList<string> KindNames =
    [
        "", "The same thing added twice", "Empty or too much input", "Another user's data", "A role that shouldn't get in",
        "Something that no longer exists", "The same action twice, fast",
    ];
    public const string Impossible = "impossible", Handled = "handled", Open = "open";
    /// <summary>D416's caps: handled cases worded per flow (the rest counted, on the developer page).</summary>
    public const int MaxHandled = 8;
    const int MaxChanges = 8, WaysShown = 3, ScanBack = 40, MaxGap = 80, GuardCodes = 4, MaxBranches = 4;
    static readonly StringComparer O = StringComparer.Ordinal;

    /// <summary>One thing the AI words: its id (B, H1…, G1…), kind, the code it may name, its place, conditions as the flow reads them.</summary>
    public sealed record Item(string Id, string Kind, string Code, string At, IReadOnlyList<string> Conditions)
    {
        public string Words => Code + " " + string.Join(" ", Conditions);
    }

    /// <summary>A code fact that makes a kind possible (<c>E6.1</c>): what it is and where.</summary>
    public sealed record Fact(string Id, string Text, string? At);

    /// <summary>One kind on one flow: its state, the facts (open) or the items closing it (handled), and why, for developers.</summary>
    public sealed record Gate(int Kind, string State, IReadOnlyList<Fact> Facts, IReadOnlyList<string> By, string Why);

    /// <summary>A flow's picks: its items, its handled groups' paths (for tested marks), its six gates, and their hash.</summary>
    public sealed record Picks(string Flow, IReadOnlyList<Item> Items, IReadOnlyDictionary<string, IReadOnlyList<TestPages.PathRow>> Paths,
        IReadOnlyList<Gate> Gates, int MoreHandled, string Hash)
    {
        public Item? Get(string id) => Items.FirstOrDefault(i => i.Id == id);
        public IEnumerable<Gate> OpenGates => Gates.Where(g => g.State == Open);
    }

    /// <summary>The picks of one behaviour flow (not shared code), read from its file and the lines it cites; null when unreadable.</summary>
    public static Picks? For(string root, TestPages.FlowRow row, Func<TestPages.PathRow, bool> isShared)
    {
        if (row.IsShared) return null;
        var path = Path.Combine(root, row.File);
        if (!File.Exists(path) || FlowFiles.Load(root, row.File) is not { } flow) return null;
        var lines = new SourceLines(root);
        var items = new List<Item> { Behaviour(flow, row) };
        if (flow["actor"] is JsonObject actor && (string?)actor["who"] is { Length: > 0 } who)
            items.Add(new Item("A", "actor", (string?)actor["why"] is { Length: > 0 } why ? $"{who} ({why})" : who, (string?)actor["at"] ?? "", []));

        // H: the flow's own exits (a shared check is listed once on the index), grouped by outcome, 🔒 first, then most ways.
        var exits = flow["exits"] as JsonArray ?? [];
        // D518: a role rule on an endpoint is not one of the flow's exits; kept out so the picks (and the kept words) don't change.
        var groups = row.Paths.Where(p => !p.Main && !p.Rule && p.Place is not null && !isShared(p))
            .GroupBy(p => p.What ?? p.Name, O).OrderBy(g => g.Any(p => p.Kind == "🔒") ? 0 : 1).ThenByDescending(g => g.Count()).ThenBy(g => g.Key, O).ToList();
        var paths = new Dictionary<string, IReadOnlyList<TestPages.PathRow>>(O) { ["B"] = [.. row.Paths.Where(p => p.Main)] };
        var handled = new List<(Item Item, List<JsonObject> Exits, bool Locked)>();
        foreach (var g in groups.Take(MaxHandled))
        {
            var id = $"H{handled.Count + 1}";
            var ways = g.Select(p => exits.OfType<JsonObject>().FirstOrDefault(e => (string?)e["at"] == p.Place)).OfType<JsonObject>().ToList();
            var code = $"{g.Key}: " + string.Join(" | ", ways.Take(WaysShown).Select(e => ((string?)e["code"] ?? "").Trim()));
            // Each way's own conditions, labelled when there are several: they never all hold together (the fresh check of D509).
            var conds = ways.Take(WaysShown).Select((e, k) => (Way: k + 1, Conds: Conds(e["conditions"])))
                .SelectMany(w => ways.Count > 1 ? w.Conds.Select(c => $"(way {w.Way}) {c}") : w.Conds).Distinct(O).ToList();
            var item = new Item(id, "handled", g.Count() > 1 ? $"{code} ({g.Count()} ways)" : code, g.First().Place!, conds);
            handled.Add((item, ways, g.Any(p => p.Kind == "🔒")));
            items.Add(item);
            paths[id] = [.. g];
        }

        var gates = Gates(flow, row, handled, lines, items, GraphFor(root));
        var hash = CanonicalJson.Hash(new JsonObject
        {
            ["items"] = new JsonArray([.. items.Select(i => (JsonNode)new JsonObject
            {
                ["id"] = i.Id, ["kind"] = i.Kind, ["code"] = i.Code, ["conditions"] = new JsonArray([.. i.Conditions.Select(c => (JsonNode)c)]),
            })]),
            ["gates"] = new JsonArray([.. gates.Select(g => (JsonNode)new JsonObject
            {
                ["kind"] = g.Kind, ["state"] = g.State, ["facts"] = new JsonArray([.. g.Facts.Select(f => (JsonNode)(f.Id + " " + f.Text))]),
            })]),
        }.ToJsonString());
        return new Picks(row.Id, items, paths, gates, Math.Max(groups.Count - MaxHandled, 0), hash);
    }

    /// <summary>B: the start, who may start it and what it changes (D416's picks), as one item the AI words as the behaviour.</summary>
    static Item Behaviour(JsonObject flow, TestPages.FlowRow row)
    {
        var start = flow["start"] as JsonObject;
        var parts = new List<string> { $"{row.Name}: starts by {(string?)start?["what"] ?? "?"} {((string?)start?["code"] ?? "").Trim()}".TrimEnd() };
        if (flow["actor"] is JsonObject a && (string?)a["who"] is { Length: > 0 } who) parts.Add($"who: {who}");
        // The start's own branches (Kavita's star: remove only if it's on the list, else add), so the AI words the whole
        // behaviour rather than the flow's name, which code took from one branch ("Remove from Want to Read", the bar 6 retry).
        var steps = (flow["steps"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var point = (string?)start?["point"] ?? "";
        var home = point.Contains('|', StringComparison.Ordinal) ? point[(point.IndexOf('|', StringComparison.Ordinal) + 1)..].Split('#')[0] : "";
        var branches = steps.Where(s => home.Length > 0 && ((string?)s["at"] ?? "").StartsWith(home + ":", StringComparison.Ordinal)
                && (s["conditions"] as JsonArray ?? []).OfType<JsonObject>().Any(c => (string?)c["kind"] is "if" or "else"))
            .Take(MaxBranches).ToList();
        foreach (var s in branches)
        {
            var when = Conds(s["conditions"]);
            parts.Add($"does: {(string?)s["what"]}{(when.Count > 0 ? $" ({string.Join("; ", when)})" : "")}");
        }
        var seen = new HashSet<string>(O);
        // A change made in more than one branch (Kavita queues the tracking update on add and on remove) carries no conditions:
        // the first branch's would read as the only one.
        var times = steps.Where(x => Changes((string?)x["kind"], (string?)x["what"] ?? "")).GroupBy(x => (string?)x["what"] ?? "", O).ToDictionary(g => g.Key, g => g.Count(), O);
        foreach (var s in steps)
        {
            var what = (string?)s["what"] ?? "";
            if (!Changes((string?)s["kind"], what) || !seen.Add(what) || seen.Count > MaxChanges) continue;
            var cw = times[what] > 1 ? [] : Conds(s["conditions"]).Take(2).ToList();
            parts.Add($"changes: {what}{(cw.Count > 0 ? $" ({string.Join("; ", cw)})" : "")}");
        }
        return new Item("B", "behaviour", string.Join("; ", parts), (string?)start?["at"] ?? "", []);
    }

    /// <summary>Conditions as the flow reads them, but a guard passed on a negation says what holds ("only if `HasChanges()`
    /// (an earlier guard)"), not "only if `!HasChanges()` is false", which the writer misread (D509's fresh check).</summary>
    static List<string> Conds(JsonNode? node)
    {
        var list = new List<string>();
        foreach (var c in (node as JsonArray ?? []).OfType<JsonObject>())
        {
            var code = ((string?)c["code"] ?? "").Trim();
            if ((string?)c["kind"] == "unless" && code.StartsWith('!') && !code.StartsWith("!=", StringComparison.Ordinal) && !TopLevelRx().IsMatch(code[1..]))
                list.Add($"only if `{Unwrap(code[1..].Trim())}` (an earlier guard)");
            else if (FlowFiles.ConditionText(c) is { } text) list.Add(text);
        }
        return list;
    }

    static string Unwrap(string code) => code.StartsWith('(') && code.EndsWith(')') ? code[1..^1].Trim() : code;

    [GeneratedRegex(@"&&|\|\||\?\?|==|!=|<|>")]
    private static partial Regex TopLevelRx();

    static bool Changes(string? kind, string what) =>
        kind is "queue" or "file" or "push" or "outside-call" or "navigate" || (kind == "database" && what.StartsWith("saves", StringComparison.Ordinal));

    // ---- the six gates (D508 (2)) ---------------------------------------------------------------------------------------

    static List<Gate> Gates(JsonObject flow, TestPages.FlowRow row, List<(Item Item, List<JsonObject> Exits, bool Locked)> handled, SourceLines lines, List<Item> items, GraphView? graph)
    {
        var steps = (flow["steps"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var checks = (flow["checks"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        // D512 (6): the server handlers' own parameters too, from the graph's declaration (Kavita's `int? userId`, a query parameter).
        var declared = graph is null ? [] : steps.Where(x => ((string?)x["what"] ?? "").StartsWith("runs ", StringComparison.Ordinal) && (string?)x["point"] is { } pt && !pt.StartsWith("ts|", StringComparison.Ordinal))
            .SelectMany(x => graph.Parameters((string)x["point"]!));
        var fields = (flow["inputs"] as JsonArray ?? []).Select(n => (string?)n).OfType<string>().Select(i => i[(i.LastIndexOf('.') + 1)..])
            .Concat(declared.Select(d => char.ToUpperInvariant(d[0]) + d[1..])).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var addresses = steps.Where(s => (string?)s["kind"] == "http").Select(s => (string?)s["what"] ?? "").ToList();
        var saves = steps.Select((s, i) => (Step: s, I: i)).Where(x => (string?)x.Step["kind"] == "database" && ((string?)x.Step["what"] ?? "").StartsWith("saves", StringComparison.Ordinal)).ToList();
        var queues = steps.Where(s => (string?)s["kind"] is "queue").ToList();
        var entities = saves.Select(x => SavedRx().Match((string?)x.Step["what"] ?? "")).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct(O).ToList();
        var actor = flow["actor"] as JsonObject;
        var who = (string?)actor?["who"] ?? "";
        var guards = new List<Item>();

        // One guard per kind of guard (all input rules are one line, not ten), its first place, its codes capped.
        var guardCodes = new Dictionary<string, List<string>>(O);
        string AddGuard(string kind, string code, string at)
        {
            var existing = guards.FirstOrDefault(g => g.Kind == kind);
            if (existing is null)
            {
                existing = new Item($"G{guards.Count + 1}", kind, "", at, []);
                guards.Add(existing);
                guardCodes[existing.Id] = [];
            }
            var codes = guardCodes[existing.Id];
            if (!codes.Contains(code.Trim(), O)) codes.Add(code.Trim());
            return existing.Id;
        }
        IEnumerable<string> HandledBy(Func<JsonObject, bool> exitMatches) =>
            handled.Where(h => h.Exits.Any(exitMatches)).Select(h => h.Item.Id);
        static string InnerIf(JsonObject e) =>
            ((string?)e["code"] ?? "") + " " + string.Join(" ", (e["conditions"] as JsonArray ?? []).OfType<JsonObject>().Take(1).Where(c => (string?)c["kind"] == "if").Select(c => (string?)c["code"] ?? ""));

        var gates = new List<Gate>();

        // E1, the same thing added twice: possible when it saves; handled when every save is guarded: by a duplicate rule or exit
        // (all saves), by its own thing's exists check, by a filter before it, or by saving only when none exists (its own `if`
        // that the thing is null or empty: Sonarr's NamingConfig default, `NamingConfigService.cs:28`).
        var e1 = new List<string>();
        var unguarded = new List<(JsonObject Step, int I)>();
        if (saves.Count > 0)
        {
            var all = new List<string>();
            foreach (var c in checks.Where(c => DuplicateRx().IsMatch(CheckText(c))))
                all.Add(AddGuard("a check before saving", (string?)c["code"] ?? (string?)c["what"] ?? "", (string?)c["at"] ?? ""));
            all.AddRange(HandledBy(e => DuplicateRx().IsMatch(((string?)e["what"] ?? "") + " " + InnerIf(e)) || ((string?)e["what"] ?? "").Contains("409", StringComparison.Ordinal)));
            foreach (var (save, i) in saves)
            {
                var own = new List<string>();
                var entity = SavedRx().Match((string?)save["what"] ?? "") is { Success: true } m ? m.Groups[1].Value : "";
                foreach (var c in checks.Where(c => entity.Length > 0 && CheckText(c).Contains(entity + "Exists", StringComparison.OrdinalIgnoreCase)))
                    own.Add(AddGuard("a check before saving", (string?)c["code"] ?? (string?)c["what"] ?? "", (string?)c["at"] ?? ""));
                if (lines.FilterBefore(steps, i) is { } f) own.Add(AddGuard("filtered before saving", f.Code, f.At));
                if (graph?.DedupeInside((string?)save["at"]) is { } dd) own.Add(AddGuard("checked inside what it calls", dd.Code, dd.At));
                if ((save["conditions"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(c => (string?)c["kind"] == "if" && MissingRx().IsMatch((string?)c["code"] ?? "")) is { } missing)
                    own.Add(AddGuard("saved only when none exists", $"if ({(string?)missing["code"]}) … {(string?)save["what"]}", (string?)missing["at"] ?? (string?)save["at"] ?? ""));
                if (own.Count == 0 && all.Count == 0) unguarded.Add((save, i));
                e1.AddRange(own);
            }
            e1.AddRange(all);
        }
        var saveFacts = unguarded.Select(x => (string?)x.Step["what"] ?? "").Distinct(O).Take(3)
            .Select(w => (Text: $"the flow {w}", At: (string?)unguarded.First(x => (string?)x.Step["what"] == w).Step["at"])).ToList();
        gates.Add(saves.Count == 0 ? MakeGate(1, Impossible, [], [], "it saves nothing")
            : unguarded.Count == 0 ? MakeGate(1, Handled, [], e1, "each save checks for, filters out or only creates what isn't there")
            : MakeGate(1, Open, saveFacts, [], "a save with no duplicate check before it"));

        // E2, empty or too much input: possible with a text or list input, or any request a signed-in user sends (its query
        // parameters aren't in `inputs`: D511's check); handled by a validation rule or an exit refusing input. D512 undid D510's
        // narrowing to flows that save: the writer reads the request and answers `none` where nothing is kept.
        var userStarts = who.Contains("signed-in", StringComparison.OrdinalIgnoreCase) || who.Contains("user", StringComparison.OrdinalIgnoreCase);
        var texts = fields.Where(f => TextFieldRx().IsMatch(f) || ListFieldRx().IsMatch(f) || SearchFieldRx().IsMatch(f)).ToList();
        var e2 = new List<string>();
        foreach (var c in checks.Where(c => ValidationRuleRx().IsMatch((string?)c["rule"] ?? "") && texts.Any(t => CheckText(c).Contains(t, StringComparison.Ordinal))))
            e2.Add(AddGuard("an input rule", (string?)c["what"] ?? (string?)c["code"] ?? "", (string?)c["at"] ?? ""));
        e2.AddRange(HandledBy(e => InputExitRx().IsMatch((string?)e["what"] ?? "")
            || (((string?)e["kind"] ?? "") is "BadRequest" or "StatusCode" && texts.Any(t => InnerIf(e).Contains(t, StringComparison.Ordinal)))));
        var e2Facts = texts.Take(4).Select(t => (Text: $"it takes {Words(t)} ({t}), and nothing checks it", At: (string?)null)).ToList();
        if (e2Facts.Count == 0 && userStarts) e2Facts.Add(("a signed-in user sends the request; read it for text, lists or numbers it takes", (string?)(flow["start"] as JsonObject)?["at"]));
        gates.Add(e2Facts.Count == 0 ? MakeGate(2, Impossible, [], [], "no text or list input and no user sends it")
            : e2.Count > 0 ? MakeGate(2, Handled, [], e2.Distinct(O).ToList(), "an input is checked before use")
            : MakeGate(2, Open, e2Facts, [], "an input with no rule on it"));

        // E3, another user's data: possible when it takes an id or a signed-in user sends the request (an id in its address or
        // query isn't always in `inputs`, D511); handled by an exit deciding access (D506 (3)).
        var ids = fields.Where(f => IdFieldRx().IsMatch(f)).ToList();
        // An address with a placeholder of its own (`/api/series/{id}`), not the base url's or a runtime-built `{*}`.
        var idAddress = addresses.FirstOrDefault(a => PlaceholderRx().IsMatch(a));
        var idFacts = ids.Take(3).Select(t => (Text: $"it takes {Words(t)} ({t})", At: (string?)null)).ToList();
        if (idAddress is not null) idFacts.Add(($"its address takes an id: {idAddress}", null));
        var e3 = handled.Where(h => h.Locked && h.Exits.Any(e => TestPages.DecidesAccess(InnerIf(e)) || TestPages.FiltersAccess((string?)e["what"] ?? ""))).Select(h => h.Item.Id).ToList();
        // Or a shared check on its way refuses by privacy or access (Kavita 7.2's `ProfilePrivacy` filter, listed once on the index).
        foreach (var sp in row.Paths.Where(p => !p.Main && !p.Rule && p.Kind == "🔒" && p.Place is not null && (PrivacyRx().IsMatch(p.What ?? "") || TestPages.FiltersAccess(p.What ?? ""))).Take(1))
            e3.Add(AddGuard("a shared access check on its way", sp.What ?? "", sp.Place!));
        // Or the rule on who may start it is a privacy or access filter on the action (Kavita's `ProfilePrivacy(queryKey = "userId")`).
        if (PrivacyRx().IsMatch(who + " " + ((string?)actor?["why"] ?? "")))
            e3.Add(AddGuard("who may start it", $"{who} ({(string?)actor?["why"]})", (string?)actor?["at"] ?? (string?)(flow["start"] as JsonObject)?["at"] ?? ""));
        // Only where the app keeps data per user: a table it reads or saves names users, accounts, owners or profiles (Sonarr's
        // Add New has none: one library, so another user's data can't be reached).
        var perUser = steps.Where(x => (string?)x["kind"] == "database").Select(x => (string?)x["what"] ?? "").FirstOrDefault(w => PerUserRx().IsMatch(w));
        if (idFacts.Count == 0 && userStarts) idFacts.Add(("a signed-in user sends the request; read it for an id it takes (in its address, query or body)", (string?)(flow["start"] as JsonObject)?["at"]));
        var refFacts = idFacts.ToList();
        if (perUser is not null) idFacts.Add(($"the app keeps data per user here: it {perUser}", null));
        gates.Add(refFacts.Count == 0 ? MakeGate(3, Impossible, [], [], "it takes no id and no user sends it")
            : perUser is null ? MakeGate(3, Impossible, [], [], "it reads and saves no data kept per user")
            : e3.Count > 0 ? MakeGate(3, Handled, [], e3, "an exit checks the user may see what the id names")
            : MakeGate(3, Open, idFacts, [], "it takes an id and no exit checks whose it is"));

        // E4, a role that shouldn't get in: possible when a signed-in user starts it; handled when the rule or an exit names a role.
        var signedIn = userStarts;
        var e4 = new List<string>();
        if (RoleRx().IsMatch(((string?)actor?["why"] ?? "") + " " + ((string?)actor?["code"] ?? "")))
            e4.Add(AddGuard("who may start it", $"{who} ({(string?)actor?["why"]})", (string?)actor?["at"] ?? (string?)(flow["start"] as JsonObject)?["at"] ?? ""));
        e4.AddRange(handled.Where(h => h.Locked && h.Exits.Any(e => RoleRx().IsMatch(((string?)e["what"] ?? "") + " " + InnerIf(e)))).Select(h => h.Item.Id));
        gates.Add(!signedIn ? MakeGate(4, Impossible, [], [], "no signed-in user starts it")
            : graph is { HasRoles: false } ? MakeGate(4, Impossible, [], [], graph.RolesWhy)
            : e4.Count > 0 ? MakeGate(4, Handled, [], e4, "a role or policy decides who may do it")
            : MakeGate(4, Open, [($"any {who} may start it ({(string?)actor?["why"] ?? "no rule named"})", (string?)actor?["at"])], [], "any signed-in user may start it; no role is checked"));

        // E5, something that no longer exists: possible when it takes an id; handled by a not-found exit or an exists rule.
        var e5 = HandledBy(e => NotFoundRx().IsMatch(((string?)e["what"] ?? "") + " " + ((string?)e["code"] ?? ""))).ToList();
        foreach (var c in checks.Where(c => ExistsRx().IsMatch(CheckText(c)) && !entities.Any(n => CheckText(c).Contains(n + "Exists", StringComparison.OrdinalIgnoreCase))))
            e5.Add(AddGuard("a check that it exists", (string?)c["what"] ?? (string?)c["code"] ?? "", (string?)c["at"] ?? ""));
        gates.Add(refFacts.Count == 0 ? MakeGate(5, Impossible, [], [], "it takes no id and no user sends it")
            : e5.Count > 0 ? MakeGate(5, Handled, [], e5.Distinct(O).ToList(), "a missing item is answered as not found")
            : MakeGate(5, Open, refFacts, [], "it takes an id and nothing answers not found"));

        // E6, the same action twice, fast (D507 (3)): possible when it saves or queues and either its button stays clickable or
        // its save has no E1 guard; handled when both are closed.
        var start = flow["start"] as JsonObject;
        var clicked = (string?)flow["kind"] == "click" || ClickRx().IsMatch((string?)start?["what"] ?? "");
        var e6Facts = new List<(string Text, string? At)>();
        var e6By = new List<string>();
        if (saves.Count + queues.Count > 0)
        {
            if (clicked && (string?)start?["at"] is { } at)
            {
                var element = lines.Element(at);
                if (element is not null && BusyRx().Match(element) is { Success: true } busy)
                    e6By.Add(AddGuard("the button is turned off while it works", $"{busy.Value} on {((string?)start!["code"] ?? "").Trim()}", at));
                else e6Facts.Add(($"its button stays clickable while it works: {((string?)start!["code"] ?? "").Trim()} has no disabled or busy binding", at));
            }
            if (unguarded.Count > 0) e6Facts.AddRange(saveFacts.Select(f => (Text: f.Text + " with no check for one already saved", f.At)));
            else e6By.AddRange(e1);
            if (saves.Count == 0 && e6Facts.Count == 0 && !clicked)
            {
                // D512 (6): a queue that drops an equal command already queued (Sonarr's `CommandQueueManager.Push`) closes it.
                foreach (var q in queues)
                {
                    if (graph?.DedupeInside((string?)q["at"]) is { } dd) e6By.Add(AddGuard("checked inside what it calls", dd.Code, dd.At));
                    else if (e6Facts.Count < 2) e6Facts.Add(($"the flow {(string?)q["what"]}", (string?)q["at"]));
                }
            }
        }
        gates.Add(saves.Count + queues.Count == 0 ? MakeGate(6, Impossible, [], [], "it saves and queues nothing")
            : e6Facts.Count == 0 ? MakeGate(6, Handled, [], e6By.Distinct(O).ToList(), "a second click or request is stopped: the button is off while it works, or a duplicate is checked or dropped")
            : MakeGate(6, Open, e6Facts, [], "a second click or request can arrive while the first is saving"));

        // Guards become items: the kind of guard, then up to four of its codes (the rest counted).
        items.AddRange(guards.Select(g =>
        {
            var codes = guardCodes[g.Id];
            var shown = string.Join(" | ", codes.Take(GuardCodes)) + (codes.Count > GuardCodes ? $" (and {codes.Count - GuardCodes} more)" : "");
            return g with { Kind = "guard", Code = $"{g.Kind}: {shown}" };
        }));
        return gates;
    }

    static Gate MakeGate(int kind, string state, IReadOnlyList<(string Text, string? At)> facts, IReadOnlyList<string> by, string why) =>
        new(kind, state, [.. facts.Select((f, i) => new Fact($"E{kind}.{i + 1}", f.Text, f.At))], [.. by.Distinct(O)], why);

    static string CheckText(JsonObject c) => $"{(string?)c["what"]} {(string?)c["code"]}";

    /// <summary>A field name in words for the AI: <c>SeriesIds</c> → "series ids".</summary>
    static string Words(string field) => SplitRx().Replace(field, " $1").Trim().ToLowerInvariant();

    [GeneratedRegex(@"^saves (\w+)")]
    private static partial Regex SavedRx();

    [GeneratedRegex(@"(?i)unique|duplicate|already")]
    private static partial Regex DuplicateRx();

    [GeneratedRegex(@"^!?\s*\(?\s*\w[\w.]*\s*(?:==\s*null|is null|\.Count\s*==\s*0)\s*\)?$|^!\s*\w[\w.]*\.Any\(\)$")]
    private static partial Regex MissingRx();

    [GeneratedRegex(@"(?i)user|account|member|owner|profile|tenant")]
    private static partial Regex PerUserRx();

    [GeneratedRegex(@"\w+Exists")]
    private static partial Regex ExistsRx();

    [GeneratedRegex(@"(?i)(?:title|name|term|query|search|text|path|url|email|description|summary|comment|note|label|message|body|password|address)$")]
    private static partial Regex TextFieldRx();

    [GeneratedRegex(@"(?i)(?:search|term|query)$")]
    private static partial Regex SearchFieldRx();

    [GeneratedRegex(@"(?:Ids|List|Items)$")]
    private static partial Regex ListFieldRx();

    [GeneratedRegex(@"(?:Id|Ids|ID|IDs|Key)$|^id$")]
    private static partial Regex IdFieldRx();

    [GeneratedRegex(@"^(?:NotEmpty|NotNull|NotBlank|Empty|EmptyCollection|Matches|Must|Length|MaximumLength|MinimumLength|MaxLength|IsValid\w*|Valid\w*|InclusiveBetween|GreaterThan\w*|LessThan\w*|EmailAddress|Custom)$")]
    private static partial Regex ValidationRuleRx();

    [GeneratedRegex(@"ValidationException|throws Argument(?:Null)?Exception|InvalidSearchTerm|Invalid\w*Exception|answers 400|answers 422")]
    private static partial Regex InputExitRx();

    /// <summary>D715: an exit that refuses input (a validation or argument error, 400 or 422), as E2 counts it.</summary>
    public static bool IsInputExit(string? what) => InputExitRx().IsMatch(what ?? "");

    // A named role or policy (`Roles = "Admin"`, `Policy = "RequireAdminRole"`), not the app's fallback policy that only asks for a sign-in.
    [GeneratedRegex(@"(?i)\broles?\s*=|(?<!fallback)policy\s*=\s*""|require\w*role|\badmin|DisallowRole|IsInRole|RequireRole")]
    private static partial Regex RoleRx();

    [GeneratedRegex(@"(?i)privacy|access filter|owner")]
    private static partial Regex PrivacyRx();

    [GeneratedRegex(@"NotFound|not found|404|does ?n[o']t exist|no longer exists")]
    private static partial Regex NotFoundRx();

    [GeneratedRegex(@"(?i)click|press|submit|tap")]
    private static partial Regex ClickRx();

    [GeneratedRegex(@"\[disabled\]|\bdisabled\b|isDisabled|isSpinning|isSaving|isSubmitting|isLoading|\bloading\b|\bbusy\b|\bpending\b")]
    private static partial Regex BusyRx();

    [GeneratedRegex(@"\{(?!base\}|\*\})[A-Za-z_][\w:?]*\}")]
    private static partial Regex PlaceholderRx();

    [GeneratedRegex(@"(?<=[a-z0-9])([A-Z])")]
    private static partial Regex SplitRx();

    /// <summary>The repo's source lines the flow file cites, read once each.</summary>
    sealed partial class SourceLines(string root)
    {
        readonly Dictionary<string, string[]?> files = new(StringComparer.Ordinal);

        string[]? File(string rel)
        {
            if (files.TryGetValue(rel, out var cached)) return cached;
            var path = Path.Combine(root, rel);
            return files[rel] = System.IO.File.Exists(path) ? System.IO.File.ReadAllLines(path) : null;
        }

        static (string File, int Line)? Split(string? at) =>
            at is not null && at.LastIndexOf(':') is var c and > 0 && int.TryParse(at[(c + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? (at[..c], n) : null;

        /// <summary>The start element's whole tag around <paramref name="at"/>: from the line opening it to the line closing it.</summary>
        public string? Element(string at)
        {
            if (Split(at) is not { } p || File(p.File) is not { } text || p.Line < 1 || p.Line > text.Length) return null;
            var from = p.Line - 1;
            for (var k = 0; k < 10 && from > 0 && !text[from].Contains('<', StringComparison.Ordinal); k++) from--;
            var to = p.Line - 1;
            for (var k = 0; k < 15 && to < text.Length - 1 && !TagEndRx().IsMatch(text[to]); k++) to++;
            return string.Join("\n", text[from..(to + 1)]);
        }

        /// <summary>A line filtering out what is already there between the handler's start and the save at step <paramref name="i"/>
        /// (Kavita <c>WantToReadController.cs:81</c>, <c>dto.SeriesIds.Except(existingIds)</c>), or null.</summary>
        public (string Code, string At)? FilterBefore(List<JsonObject> steps, int i)
        {
            if (Split((string?)steps[i]["at"]) is not { } save || File(save.File) is not { } text || save.Line > text.Length) return null;
            var from = Math.Max(save.Line - ScanBack, 1);
            // The handler the save runs in, when the flow names it in the same file (a `runs X.Y` step before the save).
            for (var k = i - 1; k >= 0; k--)
            {
                if (!((string?)steps[k]["what"] ?? "").StartsWith("runs ", StringComparison.Ordinal)) continue;
                if (Split((string?)steps[k]["at"]) is { } h && h.File == save.File && h.Line < save.Line && save.Line - h.Line <= MaxGap) from = h.Line;
                break;
            }
            for (var n = save.Line - 1; n >= from; n--)
            {
                var line = text[n - 1];
                if (n < save.Line - 1 && from == Math.Max(save.Line - ScanBack, 1) && SignatureRx().IsMatch(line)) break;
                if (IsFilter(line)) return (line.Trim(), $"{save.File}:{n}");
            }
            return null;
        }

        /// <summary>A line filtering out what is already there: <c>Except</c>, <c>Distinct</c>, <c>Any(</c>, "already", or <c>Contains(</c> in an <c>if</c> or <c>Where</c>.</summary>
        public static bool IsFilter(string line) =>
            FilterRx().IsMatch(line) || (ContainsRx().IsMatch(line) && (line.Contains("if (", StringComparison.Ordinal) || line.Contains("Where(", StringComparison.Ordinal)));

        [GeneratedRegex(@"(?<![=\-])>")]
        private static partial Regex TagEndRx();

        [GeneratedRegex(@"^\s*(?:public|private|protected|internal)\b[^=;]*\(")]
        private static partial Regex SignatureRx();

        [GeneratedRegex(@"\.(?:Except|ExceptBy|Distinct|DistinctBy)\(|\.(?:Any|AnyAsync|Exists|ExistsAsync|ContainsKey)\(|(?i)\balready\b|(?i)\bduplicate")]
        private static partial Regex FilterRx();

        [GeneratedRegex(@"\.Contains\(")]
        private static partial Regex ContainsRx();
    }
}
