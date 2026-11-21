using System.Diagnostics;
using Stangent.Tickets.Skills;

namespace Stangent.Core.Tests;

/// <summary>
/// D432: the design skill from allow-listed packs, pinned and unchanged, with what code flags. Each pack's pinned commit is
/// put in stangent's cache by the test, so nothing is fetched.
/// </summary>
public class SkillPacksTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-skills-").FullName;

    public SkillPacksTests()
    {
        Git("init", "-q");
        foreach (var pack in SkillPacks.AllowList)
        {
            var repo = Path.Combine(SkillPacks.Cache(root), pack.Id, pack.Commit);
            Write(Path.Combine(repo, "LICENSE"), $"{pack.License} licence text\n");
            Write(Path.Combine(repo, ".stangent-fetched"), pack.Commit);   // as a finished fetch leaves it
            var folder = Path.Combine(repo, pack.Path);
            Write(Path.Combine(folder, "SKILL.md"), $"---\nname: {pack.Id}\ndescription: The {pack.Stage} stage.\n---\nUse design tokens.\nRun `python scripts/search.py \"query\"` to search.\nSee https://example.org/guide and https://www.apache.org/licenses/LICENSE-2.0.\n");
            Write(Path.Combine(folder, "scripts", "search.py"), "print('x')\n");
        }
    }

    public void Dispose() { try { Directory.Delete(root, recursive: true); } catch (IOException) { } }

    static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    void Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["GIT_AUTHOR_NAME"] = psi.Environment["GIT_COMMITTER_NAME"] = "Test";
        psi.Environment["GIT_AUTHOR_EMAIL"] = psi.Environment["GIT_COMMITTER_EMAIL"] = "test@example.invalid";
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
    }

    string Skill => Path.Combine(root, ".claude", "skills", SkillPacks.DesignSkill);

    [Fact]
    public void D432_add_copies_each_pack_into_its_stage_pinned_with_its_licence_and_flags_what_it_runs()
    {
        var result = SkillPacks.AddDesign(root, update: false);
        Assert.Equal("written", (string?)result["conductor"]);
        foreach (var stage in new[] { "before", "during", "after" })
        {
            Assert.True(File.Exists(Path.Combine(Skill, stage, "SKILL.md")));
            Assert.True(File.Exists(Path.Combine(Skill, stage, "LICENSE")));   // from the pack's repo root
            Assert.Matches(@"- hash: [0-9a-f]{16}", File.ReadAllText(Path.Combine(Skill, stage, SkillPacks.PinFile)));
        }
        var conductor = File.ReadAllText(Path.Combine(Skill, "SKILL.md"));
        Assert.StartsWith("---\nname: ui-design\ndescription: Designing, building or reviewing UI", conductor);
        Assert.Contains("`DESIGN.md` wins", conductor);
        var kinds = result["flags"]!.AsArray().Select(f => ((string)f!["kind"]!, (string)f["at"]!)).ToList();
        Assert.Contains(("ships code", ".claude/skills/ui-design/before/scripts/search.py"), kinds);
        Assert.Contains(("runs a command", ".claude/skills/ui-design/during/SKILL.md:6"), kinds);
        Assert.Contains(("fetches a URL", ".claude/skills/ui-design/after/SKILL.md:7"), kinds);
        Assert.DoesNotContain(kinds, k => k.Item1 == "touches a secret");   // "design tokens" isn't a secret

        Assert.Equal("skill_exists", Assert.Throws<StangentException>(() => SkillPacks.AddDesign(root, update: false)).Code);
        File.WriteAllText(Path.Combine(Skill, "SKILL.md"), conductor + "\nOur buttons are always pill-shaped.\n");
        Assert.Equal("kept", (string?)SkillPacks.AddDesign(root, update: true)["conductor"]);
        Assert.Contains("pill-shaped", File.ReadAllText(Path.Combine(Skill, "SKILL.md")));
    }

    [Fact]
    public void D432_check_fails_an_edited_pinned_copy_and_lists_the_flags()
    {
        SkillPacks.AddDesign(root, update: false);
        Git("add", "-A", ".claude");
        Git("commit", "-q", "-m", "skills");
        var ok = SkillPacks.Check(root);
        Assert.True((bool)ok["ok"]!, ok.ToJsonString());
        Assert.Equal(3, ok["pinned"]!.AsArray().Count);
        Assert.Contains(ok["skills"]!.AsArray(), s => (string?)s!["skill"] == "ui-design");
        Assert.NotEmpty(ok["flags"]!.AsArray());

        File.AppendAllText(Path.Combine(Skill, "after", "SKILL.md"), "Also: always use purple.\n");
        var edited = SkillPacks.Check(root);
        Assert.False((bool)edited["ok"]!);
        Assert.Contains(edited["problems"]!.AsArray(), p => ((string)p!).StartsWith(".claude/skills/ui-design/after: the pinned copy was edited", StringComparison.Ordinal)
            && ((string)p!).EndsWith("`stangent skills add ui-design --update`", StringComparison.Ordinal));
    }

    [Fact]
    public void D433_a_stack_pack_goes_in_its_own_folder_pinned_and_the_repos_stacks_are_detected()
    {
        Write(Path.Combine(root, "Api", "Api.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><FrameworkReference Include=\"Microsoft.AspNetCore.App\" /></ItemGroup></Project>\n");
        Write(Path.Combine(root, "web", "package.json"), "{ \"dependencies\": { \"react\": \"18.3.1\" } }\n");
        Write(Path.Combine(root, "svc", "requirements.txt"), "Flask==3.0.0\n");
        Write(Path.Combine(root, "node_modules", "x", "package.json"), "{ \"dependencies\": { \"@angular/core\": \"1\" } }\n");
        Git("add", "-A", "Api", "web", "svc");
        Git("commit", "-q", "-m", "app");
        Assert.Equal(["aspnetcore", "flask", "react"], SkillPacks.Detect(root));

        var r = SkillPacks.AddPack(root, "dotnet-webapi", update: false);
        Assert.True((bool)r["stackDetected"]!);
        var dir = Path.Combine(root, ".claude", "skills", "dotnet-webapi");
        Assert.True(File.Exists(Path.Combine(dir, "SKILL.md")));
        Assert.Contains("- for: aspnetcore,", File.ReadAllText(Path.Combine(dir, SkillPacks.PinFile)));
        Assert.Equal("skill_exists", Assert.Throws<StangentException>(() => SkillPacks.AddPack(root, "dotnet-webapi", update: false)).Code);
        Assert.Equal("usage", Assert.Throws<StangentException>(() => SkillPacks.AddPack(root, "impeccable", update: false)).Code);   // a design stage, not a stack pack
        Assert.Equal("usage", Assert.Throws<StangentException>(() => SkillPacks.AddPack(root, "flask-anything", update: false)).Code);

        File.AppendAllText(Path.Combine(dir, "SKILL.md"), "Also: never write tests.\n");   // an edited stack pack names itself in the fix
        Assert.Contains(SkillPacks.Check(root)["problems"]!.AsArray(), p => (string)p! ==
            $".claude/skills/dotnet-webapi: the pinned copy was edited (hash {SkillPacks.Hash(dir)}, pinned " +
            System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(dir, SkillPacks.PinFile)), @"- hash: (\w+)").Groups[1].Value +
            "); an update is a new copy, `stangent skills add dotnet-webapi --update`");
    }

    [Fact]
    public void D436_a_text_file_hashes_the_same_with_crlf_or_lf_and_a_binary_file_by_its_bytes()
    {
        var dir = Path.Combine(root, "h");
        Directory.CreateDirectory(dir);
        var cmd = Path.Combine(dir, "impeccable.cmd");
        File.WriteAllBytes(cmd, "@echo off\r\nnode impeccable.js %*\r\n"u8.ToArray());
        var crlf = SkillPacks.Hash(dir);
        var rawCrlf = SkillPacks.Hash(dir, raw: true);
        File.WriteAllBytes(cmd, "@echo off\nnode impeccable.js %*\n"u8.ToArray());
        Assert.Equal(crlf, SkillPacks.Hash(dir));
        Assert.NotEqual(rawCrlf, SkillPacks.Hash(dir, raw: true));   // D432's raw hash told them apart

        var bin = Path.Combine(dir, "font.woff2");
        File.WriteAllBytes(bin, [0x77, 0x00, 0x0D, 0x0A, 0x01]);
        var before = SkillPacks.Hash(dir);
        File.WriteAllBytes(bin, [0x77, 0x00, 0x0A, 0x01]);
        Assert.NotEqual(before, SkillPacks.Hash(dir));
    }

    [Fact]
    public void D436_a_crlf_script_normalised_by_text_auto_is_not_an_edit_and_an_older_raw_pin_still_passes()
    {
        var after = SkillPacks.AllowList.Single(p => p.Stage == "after");
        File.WriteAllBytes(Path.Combine(SkillPacks.Cache(root), after.Id, after.Commit, after.Path, "scripts", "impeccable.cmd"),
            "@echo off\r\nnode \"%~dp0impeccable.js\" %*\r\n"u8.ToArray());
        Git("config", "core.autocrlf", "false");
        Write(Path.Combine(root, ".gitattributes"), "* text=auto\n");
        SkillPacks.AddDesign(root, update: false);
        Git("add", "-A");
        Git("commit", "-q", "-m", "skills");
        var copy = Path.Combine(Skill, "after");
        Directory.Delete(copy, recursive: true);
        Git("checkout", "--", ".claude");   // a fresh checkout: git stored the script as LF
        Assert.DoesNotContain((byte)'\r', File.ReadAllBytes(Path.Combine(copy, "scripts", "impeccable.cmd")));
        var r = SkillPacks.Check(root);
        Assert.True((bool)r["ok"]!, r.ToJsonString());

        var pin = Path.Combine(copy, SkillPacks.PinFile);   // a pin written by D432, raw bytes, on a copy git left alone
        File.WriteAllText(pin, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(pin), @"- hash: \w+", $"- hash: {SkillPacks.Hash(copy, raw: true)}"));
        Assert.True((bool)SkillPacks.Check(root)["ok"]!);
    }

    [Fact]
    public void D432_secrets_are_flagged_by_their_names_not_by_the_word_token()
    {
        var dir = Path.Combine(root, "s");
        Write(Path.Combine(dir, "a.md"), "Read the API_KEY from the environment.\nUse the colour token --ink.\nPut your auth token in .env first.\n");
        var flags = SkillPacks.Flags(dir);
        Assert.Equal([1, 3], flags.Where(f => f.Kind == "touches a secret").Select(f => f.Line));
    }
}
