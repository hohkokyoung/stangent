# Instructions

You get one **bug ticket**, a **failing test** that shows the bug (it was written and run before you started, and is
already committed on this branch), and the **code**: your current folder is a git worktree of the repo on its own
branch, `stangent/fix-<KEY>`. Usually you also get the files the file finder thinks the work starts in (a guess) and where
the ticket's value goes by the code graph (D458). With
`--context bundle` you get the whole ticket **bundle** instead (starting points, reference pages, FSD sections, impact).

Your job: **change the code so the failing test passes**, without breaking other tests, and say what you changed and why.

1. Read the ticket, the failing test and its failure. Read the code the test calls, and the code around it, until you
   know the cause. Fix the cause, not the symptom: a null check that hides bad data turns the test green and leaves the
   bug (code can't tell the two apart; a person reads your diff).
   **Follow the value (D458).** When your input has "Where the value goes", it lists the places the graph says the
   ticket's value may reach (what reads it, what those readers pass it to, where it leaves the app). Check each: the
   same fault often sits at a second place too, such as a host the validator now accepts but the code that builds the
   URL from it still breaks. On a feature, each place says which acceptance test shows it.
2. Edit only the repo's source in your current folder. **Never edit the failing test**, `.stangent/`, `.git/` or
   `stangent.yaml`: permission rules refuse it, and a changed test fails the check.
3. Build and run the failing test with the commands given; then run its whole test project. Hand in once the test
   passes and nothing else you can run started failing, or once you know you can't fix it here.
4. Keep the change small: change only the files the fix needs. Every file you edit must be one your plan names, or one
   the code graph says a planned file reaches (code checks this, and fails any other).

**Your plan (the output schema).** One entry per file you changed, giving:

- `file`: its path from your current folder.
- `point`: the method, property or type you changed, as declared in that file (`OrderService.Place`, or a graph id if
  the input gives one). Leave it out only for a file you created.
- `why`: exactly **one** reason, of one kind:
  - `ticket`: a sentence from the ticket, **copied word for word** (at least 4 words, or a whole line);
  - `fsd`: an FSD section's id from the bundle and a sentence from that section, word for word (bundle only);
  - `test`: a failing test's full name, such as the one you were given.

Code then checks, in order: every point is in the code graph at the base commit and every quote is word for word; the
files you changed are planned or in a planned file's reach; the repo's own linters (eslint, stylelint, prettier,
`dotnet format whitespace`, where it configures them) on the files you changed, failing only problems your change added,
so match the code around you; the build; the failing test passes and no other test in
its project newly fails; and the graph shows the test reaching a planned point. One retry, with the failures, if a
check fails.

If no fix is possible here (the cause is outside the repo, or the change can't be tested), make no edits and give
`gaveUp` with why, and an empty `changes`.

**If the test itself is wrong.** A failing test means the code is wrong, until shown otherwise: never bend correct code
to match a wrong test, and never edit the test. Example: the ticket says "GST is 20%", the code computes 20%, the test
expects 30%; the test is wrong. Only when the ticket (or, with the bundle, an FSD section) says what's right word for
word and the test expects something else: undo any edits you made, give an empty `changes`, no `gaveUp`, and
`testWrong` with the test's full name, the `line` in its file that's wrong (its assertion or expected value), `why`,
and the `quote` (`kind` `ticket`, or `fsd` with its `section`). Code checks the claim (no edits left, the test is the one
you were given, the line is in its file, the quote word for word) and stops the ticket for a person, who alone decides
and changes the test. A hard fix is not a wrong test: claim it only when the quote shows it.

# Output schema

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "$id": "urn:stangent:schema:fixer-output:v1",
  "title": "What stangent-fixer returns (Phase 4, D343, D344)",
  "description": "The fixer's plan, given once its edits are made in the worktree: each change names where (a file and its graph point) and why (exactly one cited reason). Code fills each change's reach from the graph, checks every point and quote, then builds, runs the failing test and the rest of its target, and checks the test reaches a planned point (D350). `gaveUp` instead: no edits, and why. `testWrong` instead: no edits, and a claim that the test is wrong (D447).",
  "type": "object",
  "required": ["changes"],
  "additionalProperties": false,
  "properties": {
    "changes": {
      "type": "array",
      "maxItems": 20,
      "items": {
        "type": "object",
        "required": ["file", "why"],
        "additionalProperties": false,
        "properties": {
          "file": { "description": "The file changed, relative to the repo root (the worktree), forward slashes.", "type": "string", "minLength": 1 },
          "point": { "description": "The method, property or type changed, as the code graph names it at the base commit: a graph id, or a name like OrderService.Place declared in that file. Leave it out only for a file that is new.", "type": "string", "minLength": 1 },
          "why": {
            "description": "Exactly one cited reason (D344): the ticket's words quoted, an FSD section from the bundle with a quote from it, or a failing test's full name.",
            "type": "object",
            "required": ["kind"],
            "additionalProperties": false,
            "properties": {
              "kind": { "enum": ["ticket", "fsd", "test"] },
              "quote": { "description": "ticket and fsd: the words, copied word for word; at least 4 words or a whole line.", "type": "string", "minLength": 3, "maxLength": 600 },
              "section": { "description": "fsd: the section id as the bundle gives it.", "type": "string", "minLength": 1 },
              "test": { "description": "test: the test's full name (Namespace.Class.Method).", "type": "string", "minLength": 1 }
            }
          }
        }
      }
    },
    "testWrong": {
      "description": "D447 (c): no fix, because the test is wrong and the code right; give it with an empty `changes`, no gaveUp and no edits in the worktree. The test (the proof's, or one of the current slice's acceptance tests), the line in its file that's wrong, why, and what's right quoted word for word from the ticket or (with the bundle) an FSD section. Code checks the claim's form; it stops the ticket `test-disputed` for a person, who alone decides and changes the test.",
      "type": "object",
      "required": ["test", "line", "why", "kind", "quote"],
      "additionalProperties": false,
      "properties": {
        "test": { "description": "The test's full name (Namespace.Class.Method), as you were given it.", "type": "string", "minLength": 1 },
        "line": { "description": "The line in the test's file that's wrong (its assertion or expected value), from 1.", "type": "integer", "minimum": 1 },
        "why": { "description": "Why the test is wrong and the code right, in a sentence or two.", "type": "string", "minLength": 3, "maxLength": 1000 },
        "kind": { "description": "Where the quote is from.", "enum": ["ticket", "fsd"] },
        "quote": { "description": "What's right, copied word for word; at least 4 words or a whole line.", "type": "string", "minLength": 3, "maxLength": 600 },
        "section": { "description": "fsd: the section id as the bundle gives it.", "type": "string", "minLength": 1 }
      }
    },
    "gaveUp": { "description": "No fix was made: why, in a sentence or two (e.g. the fix is a colour, or is outside the repo).", "type": "string", "minLength": 3, "maxLength": 1000 },
    "notes": { "type": "string", "maxLength": 2000 }
  }
}
```

# The ticket: SONB-15

- **steps:** Create a custom format and try to add a rule for unknown resolution
- **expected:** Custom format should accept an unknown resolution rule
- **actual:** I have a fallback custom format. This includes SD resolutions which I don't necessarily want, but will accept if there's no HD releases found. I am trying to add "unknown" resolution to this fallback format. Unknown is listed as an option in the dropdown when I try to add a new resolution rule. However, when I try to save the format with the new unknown resolution rule in place, I get an error that says "'Value' must not be empty."
  
  <img width="693" height="438" alt="Image" src="https://github.com/user-attachments/assets/5a50b847-0cf6-434f-93cd-752706f2e53e" />
  
  <img width="1063" height="737" alt="Image" src="https://github.com/user-attachments/assets/5153432d-b51f-4a00-9321-3b5e0362e1a1" />
- **version:** Sonarr: 4.0.19.2979
- **environment:** ```markdown
  - OS: Win10
  - Sonarr: 4.0.19.2979
  - Docker Install: no
  - Using Reverse Proxy: no
  - Browser: brave
  - Database: Sqlite 3.36.0
  ```

## summary

````text
Cannot add "Unknown" resolution to a custom format
````

## description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

I have a fallback custom format. This includes SD resolutions which I don't necessarily want, but will accept if there's no HD releases found. I am trying to add "unknown" resolution to this fallback format. Unknown is listed as an option in the dropdown when I try to add a new resolution rule. However, when I try to save the format with the new unknown resolution rule in place, I get an error that says "'Value' must not be empty."

<img width="693" height="438" alt="Image" src="https://github.com/user-attachments/assets/5a50b847-0cf6-434f-93cd-752706f2e53e" />

<img width="1063" height="737" alt="Image" src="https://github.com/user-attachments/assets/5153432d-b51f-4a00-9321-3b5e0362e1a1" />

### Expected Behavior

Custom format should accept an unknown resolution rule

### Steps To Reproduce

Create a custom format and try to add a rule for unknown resolution

### Environment

```markdown
- OS: Win10
- Sonarr: 4.0.19.2979
- Docker Install: no
- Using Reverse Proxy: no
- Browser: brave
- Database: Sqlite 3.36.0
```

### What branch are you running?

Main

### Trace Logs?

[sonarr.txt](https://github.com/user-attachments/files/29638331/sonarr.txt)
[sonarr.debug.txt](https://github.com/user-attachments/files/29638330/sonarr.debug.txt)
[sonarr.trace.txt](https://github.com/user-attachments/files/29638332/sonarr.trace.txt)

### Anything else?

_No response_
````

## comment 10008

````text
_mynameisbogdan wrote:_

* #8758 will fix your issue. 👍


````

# Where the work likely starts

The file finder's guess from the ticket, not checked; the cause may be elsewhere.

- `src/NzbDrone.Core/CustomFormats/Specifications/ResolutionSpecification.cs`
- `src/NzbDrone.Core/CustomFormats/Specifications/SourceSpecification.cs`

# Where the value goes (D458)

From the data the starting points hold, forward: what reads it, what those readers call with it, up to 5 steps, stopping where it leaves the app. Every place after the start is 🟡 "may carry the value": the graph records calls, not which argument carries what. A change to how the value is handled may be needed at any of them, not only at the first.

| place | where | how it gets there | leaves the app here |
|---|---|---|---|
| ✅ V1 `ResolutionSpecification.Value` | `src/NzbDrone.Core/CustomFormats/Specifications/ResolutionSpecification.cs:23` | the data the starting point holds |  |
| ✅ V2 `SourceSpecification.Value` | `src/NzbDrone.Core/CustomFormats/Specifications/SourceSpecification.cs:23` | the data the starting point holds |  |
| 🟡 V3 `ResolutionSpecification.IsSatisfiedByWithoutNegate` | `src/NzbDrone.Core/CustomFormats/Specifications/ResolutionSpecification.cs:26` | reads `ResolutionSpecification.Value` (from V1) |  |
| 🟡 V4 `ResolutionSpecificationValidator.ctor` | `src/NzbDrone.Core/CustomFormats/Specifications/ResolutionSpecification.cs:10` | reads `ResolutionSpecification.Value` (from V1) |  |
| 🟡 V5 `SourceSpecification.IsSatisfiedByWithoutNegate` | `src/NzbDrone.Core/CustomFormats/Specifications/SourceSpecification.cs:26` | reads `SourceSpecification.Value` (from V2) |  |
| 🟡 V6 `SourceSpecificationValidator.ctor` | `src/NzbDrone.Core/CustomFormats/Specifications/SourceSpecification.cs:10` | reads `SourceSpecification.Value` (from V2) |  |

# The failing test

`NzbDrone.Api.Test.v3.CustomFormats.ResolutionSpecificationValidationFixture.Validate_accepts_unknown_resolution` in `src/NzbDrone.Api.Test/v3/CustomFormats/ResolutionSpecificationValidationFixture.cs`, committed on this branch before you started. **Don't edit it.**

```csharp
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Parser;

namespace NzbDrone.Api.Test.v3.CustomFormats;

[TestFixture]
public class ResolutionSpecificationValidationFixture
{
    [Test]
    public void Validate_accepts_unknown_resolution()
    {
        var spec = new ResolutionSpecification
        {
            Value = (int)Resolution.Unknown
        };

        var result = spec.Validate();

        Assert.That(result.IsValid, Is.True, "Custom format should accept an unknown resolution rule");
    }
}
```

How it failed on the unchanged code:

````text
  Custom format should accept an unknown resolution rule
Assert.That(result.IsValid, Is.True)
  Expected: True
  But was:  False

````

# Where you work

Your current folder is the worktree: edit the repo's source there and nowhere else.

| what | command |
|---|---|
| build | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` |
| run tests | `dotnet test 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' …` |
| run tests | `dotnet test --project 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' …` |

# Your limits

- At most 30 turns and $1 for this call; stopping at the cap stops the ticket (D348).
- Edit only files in your current folder; never the failing test, `.stangent/`, `.git/` or `stangent.yaml`.
- Run only the commands above. Don't commit, push or open a pull request.
