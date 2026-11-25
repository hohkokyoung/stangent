using System.Text;
using Stangent.Graph;
using Stangent.Graph.Impact;

namespace Stangent.Core.Tests;

/// <summary>
/// D458 (1): where a value goes, on a fake graph shaped like D457's S3 (Sonarr IPv6): the ticket said the host field
/// refuses an IPv6 address; the developers also fixed building the URL from the host. The graph holds the trail: the
/// validator reads <c>Host</c>; <c>Address</c> is worked out from it; <c>BuildRequest</c> reads <c>Address</c> and hands
/// it to the request builder, which builds an <c>HttpUri</c> from it; <c>Notify</c> calls <c>BuildRequest</c> and sends
/// the request through <c>ProcessRequest</c>, an outside HTTP POST the graph couldn't follow. No model, nothing paid.
/// </summary>
public class ValuePathTests
{
    public const string Host = "Core|P:Shop.MediaSettings.Host";
    public const string ApiKey = "Core|P:Shop.MediaSettings.ApiKey";
    public const string Address = "Core|P:Shop.MediaSettings.Address";
    public const string Validator = "Core|M:Shop.MediaSettingsValidator.#ctor";
    public const string ValidHost = "Core|M:Shop.Rules.ValidHost(System.String)";
    public const string BuildRequest = "Core|M:Shop.MediaProxy.BuildRequest(System.String,Shop.MediaSettings)";
    public const string Notify = "Core|M:Shop.MediaProxy.Notify(Shop.MediaSettings,System.String)";
    public const string ProcessRequest = "Core|M:Shop.MediaProxy.ProcessRequest(Shop.Http.Request,Shop.MediaSettings)";
    public const string Builder = "Common|M:Shop.Http.RequestBuilder.#ctor(System.String)";
    public const string Build = "Common|M:Shop.Http.RequestBuilder.Build";
    public const string HttpUri = "Common|M:Shop.Http.HttpUri.#ctor(System.String)";
    public const string Post = "Common|M:Shop.Http.IHttpClient.Post(Shop.Http.Request)";
    public const string HttpPost = "Common|M:Shop.Http.HttpClient.Post(Shop.Http.Request)";
    public const string HostTest = "Tests|M:Shop.Tests.HostTests.Accepts_ipv6";
    public const string SettingsFile = "Core/MediaSettings.cs";
    public const string ProxyFile = "Core/MediaProxy.cs";
    /// <summary>The project the feature rig's <c>Core/</c> folder holds, so its test targets are found from these points.</summary>
    public const string CoreProject = "project:Core/Shop.Core.csproj";

    /// <summary>
    /// <c>Core/MediaSettings.cs</c> as <see cref="S3Graph"/> places its points: the validator's constructor on lines 4–8 (line
    /// 6 reads <c>Host</c>, line 7 <c>ApiKey</c>), the properties on 12–14.
    /// </summary>
    public const string SettingsCode = """
        namespace Shop;
        public class MediaSettingsValidator : AbstractValidator<MediaSettings>
        {
            public MediaSettingsValidator()
            {
                RuleFor(c => c.Host).ValidHost();
                RuleFor(c => c.ApiKey).NotEmpty();
            }
        }
        public class MediaSettings
        {
            public string Host { get; set; }
            public string ApiKey { get; set; }
            public string Address => $"{Host}:8096";
        }
        """;

    public static ProjectFragment S3Fragment(string project = "p")
    {
        var f = new ProjectFragment { ProjectId = project, Fingerprint = "x" };
        f.Nodes.AddRange([
            new Node("Core|T:Shop.MediaSettings", NodeKind.Type, "MediaSettings", CoreProject, SettingsFile, 10, 15),
            new Node(Host, NodeKind.Property, "MediaSettings.Host", CoreProject, SettingsFile, 12, 12),
            new Node(ApiKey, NodeKind.Property, "MediaSettings.ApiKey", CoreProject, SettingsFile, 13, 13),
            new Node(Address, NodeKind.Property, "MediaSettings.Address", CoreProject, SettingsFile, 14, 14),
            new Node(Validator, NodeKind.Method, "MediaSettingsValidator.ctor", CoreProject, SettingsFile, 4, 8),
            new Node(ValidHost, NodeKind.Method, "Rules.ValidHost", CoreProject, "Core/Rules.cs", 3, 6),
            new Node(BuildRequest, NodeKind.Method, "MediaProxy.BuildRequest", CoreProject, ProxyFile, 3, 6),
            new Node(Notify, NodeKind.Method, "MediaProxy.Notify", CoreProject, ProxyFile, 7, 10),
            new Node(ProcessRequest, NodeKind.Method, "MediaProxy.ProcessRequest", CoreProject, ProxyFile, 11, 14),
            new Node(Builder, NodeKind.Method, "RequestBuilder.ctor", "Common", "Common/RequestBuilder.cs", 5, 8),
            new Node(Build, NodeKind.Method, "RequestBuilder.Build", "Common", "Common/RequestBuilder.cs", 9, 12),
            new Node(HttpUri, NodeKind.Method, "HttpUri.ctor", "Common", "Common/HttpUri.cs", 16, 20),
            new Node(Post, NodeKind.Method, "IHttpClient.Post", "Common", "Common/IHttpClient.cs", 3, 3),
            new Node(HttpPost, NodeKind.Method, "HttpClient.Post", "Common", "Common/HttpClient.cs", 9, 30),
            new Node(HostTest, NodeKind.Method, "HostTests.Accepts_ipv6", "Tests", "Tests/HostTests.cs", 5, 9, IsTest: true),
        ]);
        f.Edges.AddRange([
            new Edge("Core|T:Shop.MediaSettings", Host, EdgeKind.Contains, Label.Certain),
            new Edge(Validator, Host, EdgeKind.Uses, Label.Certain),
            new Edge(Validator, ApiKey, EdgeKind.Uses, Label.Certain),
            new Edge(Validator, ValidHost, EdgeKind.Calls, Label.Certain),
            new Edge(Address, Host, EdgeKind.Uses, Label.Certain),
            new Edge(BuildRequest, Address, EdgeKind.Uses, Label.Certain),
            new Edge(BuildRequest, Builder, EdgeKind.Calls, Label.Certain),
            new Edge(BuildRequest, Build, EdgeKind.Calls, Label.Certain),                     // takes no argument: left out
            new Edge(BuildRequest, "System|M:System.String.Format(System.String)", EdgeKind.Calls, Label.Certain),   // a library: not in the graph
            new Edge(Builder, HttpUri, EdgeKind.Calls, Label.Certain),
            new Edge(Notify, BuildRequest, EdgeKind.Calls, Label.Certain),
            new Edge(Notify, ProcessRequest, EdgeKind.Calls, Label.Certain),
            new Edge(ProcessRequest, Post, EdgeKind.Calls, Label.Certain),
            new Edge(Post, HttpPost, EdgeKind.DispatchesTo, Label.Certain),
            new Edge(HostTest, Host, EdgeKind.Uses, Label.Certain),                            // test code: never a place
        ]);
        f.BlindSpots.Add(new BlindSpot(ProcessRequest, ProxyFile, 13, "outside HTTP POST through IHttpClient: URL built at runtime", "http-services"));
        return f;
    }

    public static CodeGraph S3Graph()
    {
        var g = new CodeGraph { Commit = "c" };
        g.Fragments["p"] = S3Fragment();
        return g;
    }

    [Fact]
    public void D458_the_value_path_follows_a_setting_through_its_readers_to_where_it_leaves_the_app()
    {
        var path = new ValuePath(S3Graph());
        var answer = path.Walk([path.Find(Host)!]);
        var places = answer.Places.ToDictionary(p => p.Node.Id);

        // The trail S3's fixer never got: Host → Address → BuildRequest → the request builder → HttpUri.
        Assert.Equal(0, places[Host].Step);
        Assert.Equal((1, "is worked out from `MediaSettings.Host`"), (places[Address].Step, places[Address].How));
        Assert.Equal((2, "reads `MediaSettings.Address`"), (places[BuildRequest].Step, places[BuildRequest].How));
        Assert.Equal(3, places[Builder].Step);
        Assert.Equal((4, places[Builder].Id), (places[HttpUri].Step, places[HttpUri].From));
        // One hop up from the method that read the data: Notify gets the request BuildRequest returns, and sends it out.
        Assert.Equal("calls `MediaProxy.BuildRequest`, and gets what it returns", places[Notify].How);
        Assert.Equal(["❓ outside HTTP POST through IHttpClient: URL built at runtime (`Core/MediaProxy.cs:13`)"], places[ProcessRequest].Leaves);
        // It stops where the value leaves the app: the HTTP client behind it isn't walked.
        Assert.False(places.ContainsKey(Post));
        Assert.False(places.ContainsKey(HttpPost));
        // The validator reads it too, and hands it on.
        Assert.Equal(1, places[Validator].Step);
        Assert.Equal(2, places[ValidHost].Step);
        // Never test code; a call taking no argument and a library call are counted, not walked.
        Assert.False(places.ContainsKey(HostTest));
        Assert.False(places.ContainsKey(Build));
        Assert.Equal((1, 1), (answer.NoArguments, answer.Outside));
        Assert.Equal(Enumerable.Range(1, answer.Places.Count).Select(i => $"V{i}"), answer.Places.Select(p => p.Id));
        Assert.Equal(answer.Places.Select(p => p.Step).Order(), answer.Places.Select(p => p.Step));   // nearest first

        // The same graph and start give the same answer.
        Assert.Equal(ValuePath.ToJson(answer, [], []).ToJsonString(), ValuePath.ToJson(new ValuePath(S3Graph()).Walk([path.Find(Host)!]), [], []).ToJsonString());
    }

    [Fact]
    public void D458_past_the_cap_where_the_value_leaves_the_app_is_still_listed_and_the_rest_counted()
    {
        var path = new ValuePath(S3Graph());
        var answer = path.Walk([path.Find(Host)!], maxPlaces: 3);
        Assert.Equal(4, answer.Places.Count);
        var end = answer.Places[^1];
        Assert.Equal(ProcessRequest, end.Node.Id);                     // past the cap, still listed (D459)
        Assert.Null(end.From);                                          // Notify, where it came from, isn't listed
        Assert.Equal("MediaProxy.Notify", end.Via);
        Assert.True(answer.More > 0);

        var md = new StringBuilder();
        ValuePath.Markdown(md, ValuePath.ToJson(answer, [], []));
        var text = md.ToString();
        Assert.Contains("## Where the value goes (D458)", text);
        Assert.Contains("| 🟡 V4 `MediaProxy.ProcessRequest` | `Core/MediaProxy.cs:11` |", text);
        Assert.Contains("(from `MediaProxy.Notify`, past the cap)", text);
        Assert.Contains($"{answer.More} more place(s)", text);
        Assert.Contains("`stangent graph value <id>` lists them all", text);
        Assert.Contains("✅ V1 `MediaSettings.Host`", text);
    }

    [Fact]
    public void D458_the_data_a_point_holds()
    {
        var path = new ValuePath(S3Graph());
        Assert.Equal([Host], path.DataOf(path.Find(Host)!).Select(n => n.Id));
        Assert.Equal([ApiKey, Host], path.DataOf(path.Find(Validator)!).Select(n => n.Id).Order(StringComparer.Ordinal));
        Assert.Equal([Host], path.DataOf(path.Find("Core|T:Shop.MediaSettings")!).Select(n => n.Id));
        Assert.Empty(path.DataOf(path.Find(HostTest)!));
        Assert.True(ValuePath.Names("RuleFor(c => c.Host).ValidHost();", path.Find(Host)!));
        Assert.False(ValuePath.Names("RuleFor(c => c.HostName).ValidHost();", path.Find(Host)!));
        Assert.True(ValuePath.TakesNoArgument(path.Find(Build)!));
        Assert.False(ValuePath.TakesNoArgument(path.Find(Builder)!));
        Assert.False(ValuePath.TakesNoArgument(new Node("ts|web/a.ts#A.build", NodeKind.Method, "A.build")));   // TypeScript lists no parameters: followed
    }

    [Fact]
    public void D458_a_property_stored_in_a_column_is_listed_as_leaving_and_its_readers_still_followed()
    {
        var g = S3Graph();
        g.Fragments["p"].Nodes.Add(new Node("column:Core|Settings.Host", NodeKind.Column, "Settings.Host"));
        g.Fragments["p"].Edges.Add(new Edge("column:Core|Settings.Host", Host, EdgeKind.Maps, Label.Guessed));
        var path = new ValuePath(g);
        var places = path.Walk([path.Find(Host)!]).Places.ToDictionary(p => p.Node.Id);
        Assert.Equal(["is stored in the column `Settings.Host`"], places[Host].Leaves);
        Assert.True(places.ContainsKey(HttpUri));   // the app still reads it: the walk goes on
    }

    [Fact]
    public void D458_a_shared_helper_is_listed_not_walked_on()
    {
        var g = S3Graph();
        var f = g.Fragments["p"];
        const string helper = "Common|M:Shop.Text.Clean(System.String)", deeper = "Common|M:Shop.Text.Trim(System.String)";
        f.Nodes.Add(new Node(helper, NodeKind.Method, "Text.Clean", "Common", "Common/Text.cs", 1, 3));
        f.Nodes.Add(new Node(deeper, NodeKind.Method, "Text.Trim", "Common", "Common/Text.cs", 4, 6));
        f.Edges.Add(new Edge(BuildRequest, helper, EdgeKind.Calls, Label.Certain));
        f.Edges.Add(new Edge(helper, deeper, EdgeKind.Calls, Label.Certain));
        for (var i = 0; i < ValuePath.SharedCallers + 1; i++)
        {
            f.Nodes.Add(new Node($"Core|M:Shop.Caller{i}.Run(System.String)", NodeKind.Method, $"Caller{i}.Run", "Core", "Core/Callers.cs", i + 1, i + 1));
            f.Edges.Add(new Edge($"Core|M:Shop.Caller{i}.Run(System.String)", helper, EdgeKind.Calls, Label.Certain));
        }
        var path = new ValuePath(g);
        var places = path.Walk([path.Find(Host)!], maxPlaces: 50).Places.ToDictionary(p => p.Node.Id);
        Assert.Contains("a helper called from 52 places: not walked on", places[helper].How);
        Assert.False(places.ContainsKey(deeper));
    }
}
