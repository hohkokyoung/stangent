namespace Stangent.Core.Tests;

/// <summary>AU.2 (D699): a new run moves the earlier run's folder under .stangent/runs/ instead of deleting it.</summary>
public sealed class RunShelfTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "stangent-runshelf-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    string Make(string rel, params (string Name, string Text)[] files)
    {
        var dir = Path.Combine(root, rel);
        Directory.CreateDirectory(dir);
        foreach (var (name, text) in files)
        {
            var path = Path.Combine(dir, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        return dir;
    }

    [Fact]
    public void An_earlier_run_is_moved_under_runs_with_everything_in_it_and_each_rerun_keeps_another()
    {
        var dir = Make(".stangent/tickets/K-1/work/questions", ("state.json", "first"), ("transcripts/a.jsonl", "t1"));
        var kept = RunShelf.Clear(dir);
        Assert.False(Directory.Exists(dir));
        Assert.NotNull(kept);
        Assert.StartsWith(Path.Combine(root, ".stangent", "runs", "tickets", "K-1", "work", "questions") + Path.DirectorySeparatorChar, kept);
        Assert.Matches(@"^\d{8}T\d{6}Z-[0-9a-f]{4}$", Path.GetFileName(kept));
        Assert.Equal("first", File.ReadAllText(Path.Combine(kept!, "state.json")));
        Assert.Equal("t1", File.ReadAllText(Path.Combine(kept!, "transcripts", "a.jsonl")));

        Make(".stangent/tickets/K-1/work/questions", ("state.json", "second"));
        var again = RunShelf.Clear(dir);
        Assert.NotEqual(kept, again);
        var all = RunShelf.Kept(dir);
        Assert.Equal(2, all.Count);
        Assert.Equal(["first", "second"], all.Select(d => File.ReadAllText(Path.Combine(d, "state.json"))).Order());
    }

    [Fact]
    public void Each_kept_folder_gets_a_line_saying_when_from_where_and_to_where()
    {
        var dir = Make(".stangent/fix/K-3", ("report.md", "r"));
        var kept = RunShelf.Clear(dir)!;
        var line = System.Text.Json.Nodes.JsonNode.Parse(Assert.Single(File.ReadAllLines(Path.Combine(root, ".stangent", "runs", RunShelf.KeptLog))))!;
        Assert.Equal("fix/K-3", (string?)line["from"]);
        Assert.Equal("runs/fix/K-3/" + Path.GetFileName(kept), (string?)line["to"]);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$", (string?)line["at"]);
        Assert.Empty(RunShelf.Kept(Path.Combine(root, ".stangent", "runs")));   // the log is not a kept run
    }

    [Fact]
    public void Scratch_outside_stangent_an_empty_folder_and_a_kept_run_itself_are_deleted_as_before()
    {
        var scratch = Make("tmp/work", ("x.txt", "x"));
        Assert.Null(RunShelf.Clear(scratch));
        Assert.False(Directory.Exists(scratch));

        var empty = Make(".stangent/pr/main/standards");
        Assert.Null(RunShelf.Clear(empty));
        Assert.False(Directory.Exists(empty));
        Assert.False(Directory.Exists(Path.Combine(root, ".stangent", "runs")));

        var inside = Make(".stangent/runs/fix/K-1/20261212T000000Z-abcd", ("report.md", "r"));
        Assert.Null(RunShelf.Clear(inside));
        Assert.False(Directory.Exists(inside));

        Assert.Null(RunShelf.Clear(Path.Combine(root, ".stangent", "nothing-here")));
    }

    [Fact]
    public void The_id_is_the_time_the_run_last_wrote_anything()
    {
        var dir = Make(".stangent/fix/K-2", ("report.md", "r"));
        var when = new DateTime(2026, 12, 3, 10, 2, 7, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Path.Combine(dir, "report.md"), when);
        Directory.SetLastWriteTimeUtc(dir, when.AddDays(-1));
        Assert.StartsWith("20261203T100207Z-", RunShelf.Id(dir));
    }
}
