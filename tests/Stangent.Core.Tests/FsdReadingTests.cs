using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Spec.Fsd;

namespace Stangent.Core.Tests;

/// <summary>D706: the reading copy of the FSD. Sentences are only put on their own lines: the words never change.</summary>
public sealed class FsdReadingTests : IDisposable
{
    const string Outline = """
        % Shop
        # 1 Orders
        Orders ship within two days of payment. A refund sends the customer an email, e.g. a receipt. Mr. Smith approves refunds over $50!
        ## 1.1 Order list
        The order list shows 20 orders per page. Is the page size fixed? No: version 2.5 lets the user pick it.
        # 2 Settings
        Settings hold the shop's currency.
        """;

    readonly TempRepo archive = new();
    readonly TempRepo repo;

    public FsdReadingTests()
    {
        repo = new TempRepo($"version: 1\nfsd: {{ archive: {{ name: a, path: '{archive.Root}', git: false }} }}\n");
        var file = Path.Combine(repo.Root, "shop.docx");
        File.WriteAllBytes(file, DocxWriter.Write(Outline));
        FsdImport.Import(repo.Repo, file);
        Committed.All(repo.Repo);
    }

    public void Dispose()
    {
        repo.Dispose();
        archive.Dispose();
    }

    static string Same(string s) => Regex.Replace(s.Trim(), @"\s+", " ");

    [Theory]
    [InlineData("Orders ship within two days. A refund sends an email.", 2)]
    [InlineData("A refund sends an email, e.g. a receipt. It goes at once.", 2)]
    [InlineData("Mr. Smith approves it. J. Doe reads it.", 2)]
    [InlineData("Is it fixed? No: version 2.5 lets the user pick it!", 2)]
    [InlineData("It says “Done.” Then it closes.", 2)]
    [InlineData("Up to 50 series. 20 per page.", 2)]
    [InlineData("one line with no full stop", 1)]
    public void A_paragraph_is_cut_into_sentences_and_joined_back_gives_it_word_for_word(string paragraph, int count)
    {
        var sentences = FsdReading.Sentences(paragraph);
        Assert.Equal(count, sentences.Count);
        Assert.Equal(Same(paragraph), string.Join(' ', sentences));
    }

    [Fact]
    public void The_reading_copy_has_the_title_once_the_version_contents_and_every_sentence_on_its_own()
    {
        var reading = FsdReading.Build(repo.Root, "shop", new DateOnly(2026, 12, 13));
        Assert.Equal("Shop", (string?)reading["title"]);
        Assert.NotNull((string?)reading["commit"]);
        Assert.Equal(["1 Orders", "1.1 Order list", "2 Settings"],
            reading["contents"]!.AsArray().Select(c => $"{(string?)c!["number"]} {(string?)c["title"]}"));
        var orders = reading["sections"]![0]!["blocks"]![0]!["sentences"]!.AsArray().Select(s => (string)s!).ToList();
        Assert.Equal(3, orders.Count);
        Assert.Equal("A refund sends the customer an email, e.g. a receipt.", orders[1]);

        // Every word of the committed FSD is in the copy, in order.
        var words = string.Join(' ', reading["sections"]!.AsArray().SelectMany(s => s!["blocks"]!.AsArray())
            .SelectMany(b => b!["sentences"]!.AsArray()).Select(s => (string)s!));
        var source = string.Join(' ', FsdDocument.Markdown(repo.Root, "shop").Split('\n')
            .Where(l => l.Trim().Length > 0 && !l.StartsWith('#') && !l.StartsWith('%') && !l.StartsWith("<!--", StringComparison.Ordinal) && l.Trim() != "Shop"));
        Assert.Equal(Same(source), words);

        var md = FsdReading.Markdown(reading);
        Assert.StartsWith("# Shop\n\nLast changed on ", md, StringComparison.Ordinal);
        Assert.Contains("Made on 13 Dec 2026.", md, StringComparison.Ordinal);
        Assert.Contains("## Contents\n\n- 1 Orders\n  - 1.1 Order list\n- 2 Settings\n", md, StringComparison.Ordinal);
        // A section's sentences are its requirements: one bullet each.
        Assert.Contains("## 1 Orders\n\n- Orders ship within two days of payment.\n- A refund sends", md, StringComparison.Ordinal);
        Assert.Contains("### 1.1 Order list", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_read_writes_the_copy_beside_the_others_and_leaves_whole_as_it_is()
    {
        var result = FsdExport.Read(repo.Root, "shop", null);
        Assert.True((bool)result["read"]!);
        var path = Path.Combine(FsdExport.DefaultDir(repo.Root, "shop"), "shop.read.md");
        Assert.StartsWith("# Shop\n", File.ReadAllText(path), StringComparison.Ordinal);
        // Another export clears only its own generated files: the reading copy stays.
        FsdExport.Run(repo.Root, "shop", null, 1500, whole: true);
        Assert.True(File.Exists(path));
    }
}
