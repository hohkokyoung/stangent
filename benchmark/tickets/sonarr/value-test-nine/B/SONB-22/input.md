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

# The ticket: SONB-22

- **steps:** 1. Import a series in Sonarr in which each video file contains multiple episodes. (In my case these are externally downloaded.)
  2. Go to "Manage Episodes"
  3. Assign episodes to the corresponding files.
  4. Click "Import"
  5. Click "Refresh & Scan"
  6. Refresh metadata in Jellyfin
- **expected:** Jellyfin should be able to recognise from the NFO file that the single video file contains multiple episodes.
- **actual:** I recently updated to 4.0.16.2944. After this update Jellyfin started not recognising multi-episode files as such. After struggling for a while I reverted back to the 4.0.15 image and after a refresh Jellyfin started recognising multi-episode files correctly.
  
  For example, this is a relevant multi-episode NFO file from 4.0.16.2944:
  
  <details><summary>4.0.16 NFO</summary>
  
  ```xml
  <?xml version="1.0" encoding="utf-8" standalone="yes"?>
  <episodedetails>
    <title>Outside Outside</title>
    <season>2</season>
    <episode>1</episode>
    <aired>2014-08-11</aired>
    <plot>The Shallots want to explore beyond the front garden, so Sarah comes up with a plan.</plot>
    <uniqueid type="tvdb" default="true">4961817</uniqueid>
    <uniqueid type="sonarr">3226</uniqueid>
    <watched>false</watched>
    <fileinfo>
      <streamdetails>
        <video>
          <aspect>1.7777778</aspect>
          <bitrate>0</bitrate>
          <codec>x264</codec>
          <framerate>23.976023976023976023976023976</framerate>
          <height>1080</height>
          <scantype>Progressive</scantype>
          <width>1920</width>
          <duration>22.268266666666666</duration>
          <durationinseconds>1336</durationinseconds>
        </video>
        <audio>
          <bitrate>128000</bitrate>
          <channels>2</channels>
          <codec>EAC3</codec>
          <language>eng</language>
        </audio>
        <subtitle>
          <language>eng</language>
        </subtitle>
      </streamdetails>
    </fileinfo>
  </episodedetails>
  <?xml version="1.0" encoding="utf-8" standalone="yes"?>
  <episodedetails>
    <title>Umbrella Bubbles</title>
    <season>2</season>
    <episode>2</episode>
    <aired>2014-08-12</aired>
    <plot>After getting muddy, Umbrella has to brave his fear of getting wet and take his first bath!</plot>
    <uniqueid type="tvdb" default="true">4962302</uniqueid>
    <uniqueid type="sonarr">3227</uniqueid>
    <watched>false</watched>
    <fileinfo>
      <streamdetails>
        <video>
          <aspect>1.7777778</aspect>
          <bitrate>0</bitrate>
          <codec>x264</codec>
          <framerate>23.976023976023976023976023976</framerate>
          <height>1080</height>
          <scantype>Progressive</scantype>
          <width>1920</width>
          <duration>22.268266666666666</duration>
          <durationinseconds>1336</durationinseconds>
        </video>
        <audio>
          <bitrate>128000</bitrate>
          <channels>2</channels>
          <codec>EAC3</codec>
          <language>eng</language>
        </audio>
        <subtitle>
          <language>eng</language>
        </subtitle>
      </streamdetails>
    </fileinfo>
  </episodedetails>
  <?xml version="1.0" encoding="utf-8" standalone="yes"?>
  <episodedetails>
    <title>Cloud Tower</title>
    <season>2</season>
    <episode>3</episode>
    <aired>2014-08-13</aired>
    <plot>A search for shade on a hot day leads Sarah and Duck to discover a fascinating tower in the park.</plot>
    <uniqueid type="tvdb" default="true">4962558</uniqueid>
    <uniqueid type="sonarr">3228</uniqueid>
    <watched>false</watched>
    <fileinfo>
      <streamdetails>
        <video>
          <aspect>1.7777778</aspect>
          <bitrate>0</bitrate>
          <codec>x264</codec>
          <framerate>23.976023976023976023976023976</framerate>
          <height>1080</height>
          <scantype>Progressive</scantype>
          <width>1920</width>
          <duration>22.268266666666666</duration>
          <durationinseconds>1336</durationinseconds>
        </video>
        <audio>
          <bitrate>128000</bitrate>
          <channels>2</channels>
          <codec>EAC3</codec>
          <language>eng</language>
        </audio>
        <subtitle>
          <language>eng</language>
        </subtitle>
      </streamdetails>
    </fileinfo>
  </episodedetails>
  ```
  
  </details>
  
  Here is the NFO for the same file from 4.0.15:
  
  <details><summary>4.0.15 NFO</summary>
  
  ```xml
  <episodedetails>
    <title>Outside Outside</title>
    <season>2</season>
    <episode>1</episode>
    <aired>2014-08-11</aired>
    <plot>The Shallots want to explore beyond the front garden, so Sarah comes up with a plan.</plot>
    <uniqueid type="tvdb" default="true">4961817</uniqueid>
    <uniqueid type="sonarr">3226</uniqueid>
    <watched>false</watched>
    <fileinfo>
      <streamdetails>
        <video>
          <aspect>1.7777778</aspect>
          <bitrate>0</bitrate>
          <codec>x264</codec>
          <framerate>23.976023976023976023976023976</framerate>
          <height>1080</height>
          <scantype>Progressive</scantype>
          <width>1920</width>
          <duration>22.268266666666666</duration>
          <durationinseconds>1336</durationinseconds>
        </video>
        <audio>
          <bitrate>128000</bitrate>
          <channels>2</channels>
          <codec>EAC3</codec>
          <language>eng</language>
        </audio>
        <subtitle>
          <language>eng</language>
        </subtitle>
      </streamdetails>
    </fileinfo>
  </episodedetails>
  <episodedetails>
    <title>Umbrella Bubbles</title>
    <season>2</season>
    <episode>2</episode>
    <aired>2014-08-12</aired>
    <plot>After getting muddy, Umbrella has to brave his fear of getting wet and take his first bath!</plot>
    <uniqueid type="tvdb" default="true">4962302</uniqueid>
    <uniqueid type="sonarr">3227</uniqueid>
    <watched>false</watched>
    <fileinfo>
      <streamdetails>
        <video>
          <aspect>1.7777778</aspect>
          <bitrate>0</bitrate>
          <codec>x264</codec>
          <framerate>23.976023976023976023976023976</framerate>
          <height>1080</height>
          <scantype>Progressive</scantype>
          <width>1920</width>
          <duration>22.268266666666666</duration>
          <durationinseconds>1336</durationinseconds>
        </video>
        <audio>
          <bitrate>128000</bitrate>
          <channels>2</channels>
          <codec>EAC3</codec>
          <language>eng</language>
        </audio>
        <subtitle>
          <language>eng</language>
        </subtitle>
      </streamdetails>
    </fileinfo>
  </episodedetails>
  <episodedetails>
    <title>Cloud Tower</title>
    <season>2</season>
    <episode>3</episode>
    <aired>2014-08-13</aired>
    <plot>A search for shade on a hot day leads Sarah and Duck to discover a fascinating tower in the park.</plot>
    <uniqueid type="tvdb" default="true">4962558</uniqueid>
    <uniqueid type="sonarr">3228</uniqueid>
    <watched>false</watched>
    <fileinfo>
      <streamdetails>
        <video>
          <aspect>1.7777778</aspect>
          <bitrate>0</bitrate>
          <codec>x264</codec>
          <framerate>23.976023976023976023976023976</framerate>
          <height>1080</height>
          <scantype>Progressive</scantype>
          <width>1920</width>
          <duration>22.268266666666666</duration>
          <durationinseconds>1336</durationinseconds>
        </video>
        <audio>
          <bitrate>128000</bitrate>
          <channels>2</channels>
          <codec>EAC3</codec>
          <language>eng</language>
        </audio>
        <subtitle>
          <language>eng</language>
        </subtitle>
      </streamdetails>
    </fileinfo>
  </episodedetails
  ```
  
  </details>
  
  There difference seems to be that the 4.0.15 NFO (which works with Jellyfin) does not contain lines containing `<?xml version="1.0" encoding="utf-8" standalone="yes"?>`.
  
  I don't know if this is a problem with Jellyfin or Sonarr. I know neither about nfo nor xml specs. I tried putting both versions in XML validators and both fail with different results.
- **version:** Sonarr: 4.0.16.2944
- **environment:** ```markdown
  - OS: Debian GNU/Linux 13 (trixie)
  - Sonarr: 4.0.16.2944
  - Docker Install: Yes (Podman)
  - Using Reverse Proxy: No
  - Browser: Not relevant
  - Database: Sqlite
  ```

## summary

````text
NFO metadata writer for multi-episode files might be broken
````

## description

````text
### Is there an existing issue for this?

- [x] I have searched the existing open and closed issues

### Current Behavior

I recently updated to 4.0.16.2944. After this update Jellyfin started not recognising multi-episode files as such. After struggling for a while I reverted back to the 4.0.15 image and after a refresh Jellyfin started recognising multi-episode files correctly.

For example, this is a relevant multi-episode NFO file from 4.0.16.2944:

<details><summary>4.0.16 NFO</summary>

```xml
<?xml version="1.0" encoding="utf-8" standalone="yes"?>
<episodedetails>
  <title>Outside Outside</title>
  <season>2</season>
  <episode>1</episode>
  <aired>2014-08-11</aired>
  <plot>The Shallots want to explore beyond the front garden, so Sarah comes up with a plan.</plot>
  <uniqueid type="tvdb" default="true">4961817</uniqueid>
  <uniqueid type="sonarr">3226</uniqueid>
  <watched>false</watched>
  <fileinfo>
    <streamdetails>
      <video>
        <aspect>1.7777778</aspect>
        <bitrate>0</bitrate>
        <codec>x264</codec>
        <framerate>23.976023976023976023976023976</framerate>
        <height>1080</height>
        <scantype>Progressive</scantype>
        <width>1920</width>
        <duration>22.268266666666666</duration>
        <durationinseconds>1336</durationinseconds>
      </video>
      <audio>
        <bitrate>128000</bitrate>
        <channels>2</channels>
        <codec>EAC3</codec>
        <language>eng</language>
      </audio>
      <subtitle>
        <language>eng</language>
      </subtitle>
    </streamdetails>
  </fileinfo>
</episodedetails>
<?xml version="1.0" encoding="utf-8" standalone="yes"?>
<episodedetails>
  <title>Umbrella Bubbles</title>
  <season>2</season>
  <episode>2</episode>
  <aired>2014-08-12</aired>
  <plot>After getting muddy, Umbrella has to brave his fear of getting wet and take his first bath!</plot>
  <uniqueid type="tvdb" default="true">4962302</uniqueid>
  <uniqueid type="sonarr">3227</uniqueid>
  <watched>false</watched>
  <fileinfo>
    <streamdetails>
      <video>
        <aspect>1.7777778</aspect>
        <bitrate>0</bitrate>
        <codec>x264</codec>
        <framerate>23.976023976023976023976023976</framerate>
        <height>1080</height>
        <scantype>Progressive</scantype>
        <width>1920</width>
        <duration>22.268266666666666</duration>
        <durationinseconds>1336</durationinseconds>
      </video>
      <audio>
        <bitrate>128000</bitrate>
        <channels>2</channels>
        <codec>EAC3</codec>
        <language>eng</language>
      </audio>
      <subtitle>
        <language>eng</language>
      </subtitle>
    </streamdetails>
  </fileinfo>
</episodedetails>
<?xml version="1.0" encoding="utf-8" standalone="yes"?>
<episodedetails>
  <title>Cloud Tower</title>
  <season>2</season>
  <episode>3</episode>
  <aired>2014-08-13</aired>
  <plot>A search for shade on a hot day leads Sarah and Duck to discover a fascinating tower in the park.</plot>
  <uniqueid type="tvdb" default="true">4962558</uniqueid>
  <uniqueid type="sonarr">3228</uniqueid>
  <watched>false</watched>
  <fileinfo>
    <streamdetails>
      <video>
        <aspect>1.7777778</aspect>
        <bitrate>0</bitrate>
        <codec>x264</codec>
        <framerate>23.976023976023976023976023976</framerate>
        <height>1080</height>
        <scantype>Progressive</scantype>
        <width>1920</width>
        <duration>22.268266666666666</duration>
        <durationinseconds>1336</durationinseconds>
      </video>
      <audio>
        <bitrate>128000</bitrate>
        <channels>2</channels>
        <codec>EAC3</codec>
        <language>eng</language>
      </audio>
      <subtitle>
        <language>eng</language>
      </subtitle>
    </streamdetails>
  </fileinfo>
</episodedetails>
```

</details>

Here is the NFO for the same file from 4.0.15:

<details><summary>4.0.15 NFO</summary>

```xml
<episodedetails>
  <title>Outside Outside</title>
  <season>2</season>
  <episode>1</episode>
  <aired>2014-08-11</aired>
  <plot>The Shallots want to explore beyond the front garden, so Sarah comes up with a plan.</plot>
  <uniqueid type="tvdb" default="true">4961817</uniqueid>
  <uniqueid type="sonarr">3226</uniqueid>
  <watched>false</watched>
  <fileinfo>
    <streamdetails>
      <video>
        <aspect>1.7777778</aspect>
        <bitrate>0</bitrate>
        <codec>x264</codec>
        <framerate>23.976023976023976023976023976</framerate>
        <height>1080</height>
        <scantype>Progressive</scantype>
        <width>1920</width>
        <duration>22.268266666666666</duration>
        <durationinseconds>1336</durationinseconds>
      </video>
      <audio>
        <bitrate>128000</bitrate>
        <channels>2</channels>
        <codec>EAC3</codec>
        <language>eng</language>
      </audio>
      <subtitle>
        <language>eng</language>
      </subtitle>
    </streamdetails>
  </fileinfo>
</episodedetails>
<episodedetails>
  <title>Umbrella Bubbles</title>
  <season>2</season>
  <episode>2</episode>
  <aired>2014-08-12</aired>
  <plot>After getting muddy, Umbrella has to brave his fear of getting wet and take his first bath!</plot>
  <uniqueid type="tvdb" default="true">4962302</uniqueid>
  <uniqueid type="sonarr">3227</uniqueid>
  <watched>false</watched>
  <fileinfo>
    <streamdetails>
      <video>
        <aspect>1.7777778</aspect>
        <bitrate>0</bitrate>
        <codec>x264</codec>
        <framerate>23.976023976023976023976023976</framerate>
        <height>1080</height>
        <scantype>Progressive</scantype>
        <width>1920</width>
        <duration>22.268266666666666</duration>
        <durationinseconds>1336</durationinseconds>
      </video>
      <audio>
        <bitrate>128000</bitrate>
        <channels>2</channels>
        <codec>EAC3</codec>
        <language>eng</language>
      </audio>
      <subtitle>
        <language>eng</language>
      </subtitle>
    </streamdetails>
  </fileinfo>
</episodedetails>
<episodedetails>
  <title>Cloud Tower</title>
  <season>2</season>
  <episode>3</episode>
  <aired>2014-08-13</aired>
  <plot>A search for shade on a hot day leads Sarah and Duck to discover a fascinating tower in the park.</plot>
  <uniqueid type="tvdb" default="true">4962558</uniqueid>
  <uniqueid type="sonarr">3228</uniqueid>
  <watched>false</watched>
  <fileinfo>
    <streamdetails>
      <video>
        <aspect>1.7777778</aspect>
        <bitrate>0</bitrate>
        <codec>x264</codec>
        <framerate>23.976023976023976023976023976</framerate>
        <height>1080</height>
        <scantype>Progressive</scantype>
        <width>1920</width>
        <duration>22.268266666666666</duration>
        <durationinseconds>1336</durationinseconds>
      </video>
      <audio>
        <bitrate>128000</bitrate>
        <channels>2</channels>
        <codec>EAC3</codec>
        <language>eng</language>
      </audio>
      <subtitle>
        <language>eng</language>
      </subtitle>
    </streamdetails>
  </fileinfo>
</episodedetails
```

</details>

There difference seems to be that the 4.0.15 NFO (which works with Jellyfin) does not contain lines containing `<?xml version="1.0" encoding="utf-8" standalone="yes"?>`.

I don't know if this is a problem with Jellyfin or Sonarr. I know neither about nfo nor xml specs. I tried putting both versions in XML validators and both fail with different results.

### Expected Behavior

Jellyfin should be able to recognise from the NFO file that the single video file contains multiple episodes.

### Steps To Reproduce

1. Import a series in Sonarr in which each video file contains multiple episodes. (In my case these are externally downloaded.)
2. Go to "Manage Episodes"
3. Assign episodes to the corresponding files.
4. Click "Import"
5. Click "Refresh & Scan"
6. Refresh metadata in Jellyfin

### Environment

```markdown
- OS: Debian GNU/Linux 13 (trixie)
- Sonarr: 4.0.16.2944
- Docker Install: Yes (Podman)
- Using Reverse Proxy: No
- Browser: Not relevant
- Database: Sqlite
```

### What branch are you running?

Main

### Trace Logs?

Not needed I think.

### Anything else?

_No response_
````

## comment 10015

````text
_thezoggy wrote:_

per docs on jellyfin and support form, the line to define the xml deceleration is present in every example and note. so i doubt this is your actual issue and more of the fact of where the .nfo is placed/named or just stale caching on your side.

which metadata option are you using? I assume its xbmc as that was the one that recently got updated...  why not use plex?

settings > metadata > ??
````

## comment 10016

````text
_kartikynwa wrote:_

@thezoggy I am using the Emby exporter. Felt the natural choice since Jellyfin is an Emby fork and it has worked well for years. And still does except for this small issue.

> more of the fact of where the .nfo is placed/named or just stale caching on your side

No. The NFO is placed where it should be and I am rebuilding Jellyfin metadata from scratch to make sure.

> the line to define the xml deceleration is present in every example and note

This is true. After reading this I did some more testing. If there is only declaration line (at the top of the file), the metadata is read as it should.

<details><summary>Screenshot</summary>

<img width="1180" height="249" alt="Image" src="https://github.com/user-attachments/assets/d8a1b125-bb68-4e62-9fa3-b850bf4efc66" />

</details>

The problem seems to be that there are three declarations in the 4.0.16 NFO. If I use that NFO then the metadata is not read properly.

<details><summary>Screenshot</summary>

<img width="1180" height="249" alt="Image" src="https://github.com/user-attachments/assets/efe9a318-c5f5-4e30-900b-f81882d5b69a" />

</details>

If I remove the second and third declarations the metadata is parsed properly again.
````

## comment 10017

````text
_thezoggy wrote:_

Indeed the multiple declarations is not expected, only noticed the top entry and thought that was what you were calling out as the issue.  Ty for reporting
````

# Where the work likely starts

The file finder's guess from the ticket, not checked; the cause may be elsewhere.

- `src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadata.cs`

# Where the value goes (D458)

From the data the starting points hold, forward: what reads it, what those readers call with it, up to 5 steps, stopping where it leaves the app. Every place after the start is 🟡 "may carry the value": the graph records calls, not which argument carries what. A change to how the value is handled may be needed at any of them, not only at the first.

| place | where | how it gets there | leaves the app here |
|---|---|---|---|
| ✅ V1 `XbmcMetadata._logger` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadata.cs:26` | the data the starting point holds |  |
| ✅ V2 `LazyLoaded.Value` | `src/NzbDrone.Core/Datastore/LazyLoaded.cs:34` | the data the starting point holds |  |
| ✅ V3 `ModelBase.Id` | `src/NzbDrone.Core/Datastore/ModelBase.cs:8` | the data the starting point holds | is stored in the column `AutoTagging.Id`; is stored in the column `Blocklist.Id`; is stored in the column `Commands.Id`; is stored in the column `Config.Id`; is stored in the column `CustomFilters.Id`; is stored in the column `CustomFormats.Id`; is stored in the column `DelayProfiles.Id`; is stored in the column `DownloadClientStatus.Id`; is stored in the column `DownloadClients.Id`; is stored in the column `DownloadHistory.Id`; is stored in the column `EpisodeFiles.Id`; is stored in the column `Episodes.Id`; is stored in the column `ExtraFiles.Id`; is stored in the column `History.Id`; is stored in the column `ImportListExclusions.Id`; is stored in the column `ImportListItems.Id`; is stored in the column `ImportListStatus.Id`; is stored in the column `ImportLists.Id`; is stored in the column `IndexerStatus.Id`; is stored in the column `Indexers.Id`; is stored in the column `Logs.Id`; is stored in the column `Metadata.Id`; is stored in the column `MetadataFiles.Id`; is stored in the column `NamingConfig.Id`; is stored in the column `NotificationStatus.Id`; is stored in the column `Notifications.Id`; is stored in the column `PendingReleases.Id`; is stored in the column `QualityDefinitions.Id`; is stored in the column `QualityProfiles.Id`; is stored in the column `ReleaseProfiles.Id`; is stored in the column `RemotePathMappings.Id`; is stored in the column `RootFolders.Id`; is stored in the column `SceneMappings.Id`; is stored in the column `ScheduledTasks.Id`; is stored in the column `Series.Id`; is stored in the column `SubtitleFiles.Id`; is stored in the column `Tags.Id`; is stored in the column `UpdateHistory.Id`; is stored in the column `Users.Id` |
| ✅ V4 `XbmcMetadataSettings.EpisodeImageThumb` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadataSettings.cs:39` | the data the starting point holds |  |
| ✅ V5 `XbmcMetadataSettings.EpisodeMetadata` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadataSettings.cs:36` | the data the starting point holds |  |
| ✅ V6 `MetadataBase.Settings` | `src/NzbDrone.Core/Extras/Metadata/MetadataBase.cs:52` | the data the starting point holds |  |
| ✅ V7 `MediaCover.CoverType` | `src/NzbDrone.Core/MediaCover/MediaCover.cs:18` | the data the starting point holds |  |
| ✅ V8 `MediaCover.RemoteUrl` | `src/NzbDrone.Core/MediaCover/MediaCover.cs:20` | the data the starting point holds |  |
| ✅ V9 `EpisodeFile.Episodes` | `src/NzbDrone.Core/MediaFiles/EpisodeFile.cs:28` | the data the starting point holds |  |
| ✅ V10 `EpisodeFile.MediaInfo` | `src/NzbDrone.Core/MediaFiles/EpisodeFile.cs:27` | the data the starting point holds |  |
| ✅ V11 `EpisodeFile.RelativePath` | `src/NzbDrone.Core/MediaFiles/EpisodeFile.cs:17` | the data the starting point holds | is stored in the column `EpisodeFiles.RelativePath` |
| ✅ V12 `MediaInfoModel.AudioBitrate` | `src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs:44` | the data the starting point holds |  |
| ✅ V13 `MediaInfoModel.AudioChannels` | `src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs:50` | the data the starting point holds |  |
| ✅ V14 `MediaInfoModel.AudioLanguages` | `src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs:56` | the data the starting point holds |  |
| ✅ V15 `MediaInfoModel.Height` | `src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs:34` | the data the starting point holds |  |
| ✅ V16 `Episode.AirDate` | `src/NzbDrone.Core/Tv/Episode.cs:24` | the data the starting point holds | is stored in the column `Episodes.AirDate` |
| ✅ V17 `Episode.AiredAfterSeasonNumber` | `src/NzbDrone.Core/Tv/Episode.cs:32` | the data the starting point holds | is stored in the column `Episodes.AiredAfterSeasonNumber` |
| ✅ V18 `Episode.AiredBeforeEpisodeNumber` | `src/NzbDrone.Core/Tv/Episode.cs:34` | the data the starting point holds | is stored in the column `Episodes.AiredBeforeEpisodeNumber` |
| ✅ V19 `Episode.AiredBeforeSeasonNumber` | `src/NzbDrone.Core/Tv/Episode.cs:33` | the data the starting point holds | is stored in the column `Episodes.AiredBeforeSeasonNumber` |
| ✅ V20 `Episode.EpisodeNumber` | `src/NzbDrone.Core/Tv/Episode.cs:22` | the data the starting point holds | is stored in the column `Episodes.EpisodeNumber` |
| ✅ V21 `Episode.Overview` | `src/NzbDrone.Core/Tv/Episode.cs:26` | the data the starting point holds | is stored in the column `Episodes.Overview` |
| ✅ V22 `Episode.SeasonNumber` | `src/NzbDrone.Core/Tv/Episode.cs:21` | the data the starting point holds | is stored in the column `Episodes.SeasonNumber` |
| ✅ V23 `Episode.Title` | `src/NzbDrone.Core/Tv/Episode.cs:23` | the data the starting point holds | is stored in the column `Episodes.Title` |
| ✅ V24 `Episode.TvdbId` | `src/NzbDrone.Core/Tv/Episode.cs:19` | the data the starting point holds | is stored in the column `Episodes.TvdbId` |
| ✅ V25 `Series.Path` | `src/NzbDrone.Core/Tv/Series.cs:48` | the data the starting point holds | is stored in the column `Series.Path` |

- 2193 more place(s) within 5 steps past the cap of 15 (where the value leaves the app is always listed): `stangent graph value <id>` lists them all.
- 36 place(s) one step past the last one walked, not listed.
- 42 call(s) to a member with more than 3 implementations: listed, not followed.
- 172 call(s) into code the graph doesn't hold (a library), not followed.
- 174 call(s) to a method taking no argument, left out: the value can't go in as one.

# The failing test

`NzbDrone.Api.Test.XbmcMultiEpisodeNfoFixture.should_write_single_xml_declaration_for_multi_episode_nfo` in `src/NzbDrone.Api.Test/XbmcMultiEpisodeNfoFixture.cs`, committed on this branch before you started. **Don't edit it.**

```csharp
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NLog;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Extras.Metadata;
using NzbDrone.Core.Extras.Metadata.Consumers.Xbmc;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Tags;
using NzbDrone.Core.Tv;

namespace NzbDrone.Api.Test
{
    [TestFixture]
    public class XbmcMultiEpisodeNfoFixture
    {
        [Test]
        public void should_write_single_xml_declaration_for_multi_episode_nfo()
        {
            var metadata = new XbmcMetadata(
                new Mock<IDetectXbmcNfo>().Object,
                new Mock<IDiskProvider>().Object,
                new Mock<IMapCoversToLocal>().Object,
                new Mock<ITagRepository>().Object,
                LogManager.GetCurrentClassLogger());

            metadata.Definition = new MetadataDefinition
            {
                Settings = new XbmcMetadataSettings { EpisodeMetadata = true }
            };

            var series = new Series { Path = "/tv/Series" };

            var episodes = new List<Episode>
            {
                new Episode { Id = 1, SeasonNumber = 2, EpisodeNumber = 1, Title = "One", Images = new List<MediaCover>() },
                new Episode { Id = 2, SeasonNumber = 2, EpisodeNumber = 2, Title = "Two", Images = new List<MediaCover>() },
                new Episode { Id = 3, SeasonNumber = 2, EpisodeNumber = 3, Title = "Three", Images = new List<MediaCover>() }
            };

            var episodeFile = new EpisodeFile
            {
                RelativePath = "Season 2/Series - S02E01-E03.mkv",
                Episodes = new LazyLoaded<List<Episode>>(episodes)
            };

            var result = metadata.EpisodeMetadata(series, episodeFile);

            result.Contents.Split("<?xml").Length.Should().Be(2, "Jellyfin only recognises multi-episode NFO files with a single XML declaration at the top");
        }
    }
}
```

How it failed on the unchanged code:

````text
Expected value to be 2 because Jellyfin only recognises multi-episode NFO files with a single XML declaration at the top, but found 4.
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
