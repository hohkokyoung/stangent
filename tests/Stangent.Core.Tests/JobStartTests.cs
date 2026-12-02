using Stangent.Core;
using Stangent.Flows;
using Stangent.Graph;

namespace Stangent.Core.Tests;

/// <summary>
/// D568: a flow whose start is an interface or abstract member (Kavita's <c>RecurringJob.AddOrUpdate&lt;ICleanupService&gt;(…,
/// x =&gt; x.CleanupWantToRead(…))</c>) has no code of its own, so the walk starts in what runs it, as a call to it would: one
/// implementation is a certain step, several are one 🟡 branch each. Built from C# added to a copy of the Shop fixture, with the
/// jobs' <c>is-job</c> facts added by hand. Each member is declared on its own line, as real code is: "has code of its own" is
/// read from the declaration's lines (FlowGraph.WrittenBody), so <c>interface I { void M(); }</c> on one line reads as code.
/// </summary>
public sealed class JobStartTests : IAsyncLifetime
{
    const string Code = """
        namespace Shop.Core;

        public interface IShelfCleanup
        {
            void Sweep();
        }

        public class ShelfCleanup : IShelfCleanup
        {
            public void Sweep() => SweepNow();
            static void SweepNow() { System.Console.WriteLine("swept"); }
        }

        public interface IShelfTidy
        {
            void Tidy();
        }

        public class FrontTidy : IShelfTidy
        {
            public void Tidy() => System.Console.WriteLine("front");
        }

        public class BackTidy : IShelfTidy
        {
            public void Tidy() => System.Console.WriteLine("back");
        }

        public abstract class ShelfTask
        {
            public abstract void Run();
        }

        public class RestockTask : ShelfTask
        {
            public override void Run() => Restock();
            static void Restock() { System.Console.WriteLine("restocked"); }
        }

        public class PlainJob
        {
            public void Go() => Step();
            static void Step() { System.Console.WriteLine("went"); }
        }
        """;

    const string M = "Shop.Core|M:Shop.Core.";
    readonly string root = ShopCopy.Create();
    CodeGraph graph = null!;
    FlowSet set = null!;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(root, "Shop.Core", "JobStarts.cs"), Code, ct);
        (graph, _) = await GraphBuilder.BuildAsync(StangentRepo.Discover(root), new BuildOptions(Restore: false), ct);
        var jobs = new ProjectFragment { ProjectId = "JobStarts", Fingerprint = "" };
        foreach (var (start, id) in new[] { ("IShelfCleanup.Sweep", "d568-sweep"), ("IShelfTidy.Tidy", "d568-tidy"), ("ShelfTask.Run", "d568-restock"), ("PlainJob.Go", "d568-plain") })
            jobs.Facts.Add(new Fact("test", "is-job", $"{M}{start}", "Shop.Core/JobStarts.cs", 1, new Dictionary<string, string> { ["kind"] = "recurring", ["id"] = id }));
        graph.Fragments["JobStarts"] = jobs;
        set = FlowBuilder.Build(graph, root);
    }

    public ValueTask DisposeAsync()
    {
        Directory.Delete(root, recursive: true);
        return ValueTask.CompletedTask;
    }

    Flow Job(string id) => set.Flows.Single(f => f.Kind == "job" && f.Name == id);

    [Fact]
    public void A_job_started_at_an_interface_method_with_one_implementation_runs_it_certainly_and_walks_on_into_it()
    {
        var flow = Job("d568-sweep");
        Assert.Equal(M + "IShelfCleanup.Sweep", flow.Start.Point);
        var runs = Assert.Single(flow.Steps, s => s.From is null);
        Assert.Equal(M + "ShelfCleanup.Sweep", runs.Point);
        Assert.Equal("runs ShelfCleanup.Sweep", runs.What);
        Assert.False(runs.Guessed);
        // The implementation's own calls hang from that step.
        var now = Assert.Single(flow.Steps, s => s.Point == M + "ShelfCleanup.SweepNow");
        Assert.Equal(runs.N, now.From);
    }

    [Fact]
    public void A_job_started_at_an_interface_method_with_several_implementations_walks_each_as_a_guess_saying_which()
    {
        var flow = Job("d568-tidy");
        var runs = flow.Steps.Where(s => s.From is null).ToList();
        Assert.Equal([M + "BackTidy.Tidy", M + "FrontTidy.Tidy"], runs.Select(s => s.Point).Order(StringComparer.Ordinal));
        Assert.All(runs, s => Assert.True(s.Guessed));
        Assert.All(runs, s => Assert.StartsWith("one of 2: ", s.GuessReason, StringComparison.Ordinal));
        Assert.Equal(2, flow.Guesses.Count);
    }

    [Fact]
    public void A_job_started_at_an_abstract_method_runs_its_override()
    {
        var flow = Job("d568-restock");
        var runs = Assert.Single(flow.Steps, s => s.From is null);
        Assert.Equal(M + "RestockTask.Run", runs.Point);
        Assert.False(runs.Guessed);
        Assert.Contains(flow.Steps, s => s.Point == M + "RestockTask.Restock" && s.From == runs.N);
    }

    [Fact]
    public void A_job_started_at_a_method_with_its_own_code_still_starts_in_that_code()
    {
        var flow = Job("d568-plain");
        var step = Assert.Single(flow.Steps);
        Assert.Equal(M + "PlainJob.Step", step.Point);
        Assert.Null(step.From);
    }

    [Fact]
    public void The_flows_written_from_such_starts_pass_the_check()
    {
        FlowFiles.Write(root, set);
        var check = FlowFiles.Check(root, graph, new FlowSettings());
        Assert.True((bool)check["ok"]!, check.ToJsonString());
    }
}
