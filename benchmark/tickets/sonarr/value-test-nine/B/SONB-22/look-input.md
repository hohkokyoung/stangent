# Instructions

Your fix passes every check: the failing test passes and nothing else broke. Before it's handed in, take **a second
look** (D461). You now know exactly what the flaw was. The same flaw often sits in a second place too: a sibling
validator with the same wrong rule, a second message builder that reads the same empty list, the code that builds a URL
from the host the validator now accepts. The code graph lists the places the ticket's value may reach that your change
didn't touch. Go through **each one**:

1. Open the place in the code (its file and lines are given) and read it.
2. If it has **the same flaw** you fixed, fix it the same way now, in your current folder, and answer `fixed` with one
   line saying what you changed.
3. If it doesn't, answer `not-same` with one line saying why, and copy into `line` **one line of that place's code,
   word for word**, that shows it (the line that already handles the case, or that never sees the value). Code checks
   the line is inside that place's lines.

Answer every place once; code refuses a place left out, a `fixed` place whose lines are unchanged, and a quoted line that
isn't in that place. List every file you edit now in `changes`, with the same fields as your fix's plan: its `why` is
either `test` with the full name of a test listed below, or `ticket` with words copied **word for word** from the ticket
below (at least 4 words, or a whole line). The ticket's key alone (`SONB-15`) is not a quote, and code refuses it.
Then build and run the tests with the commands given: code runs every check again on your new edits; if one fails you
get one retry with the failure, and if it fails again your edits are put back and your first fix stands. Don't change
anything else, and never edit the failing test.

# Output schema

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "$id": "urn:stangent:schema:second-look-output:v1",
  "title": "What the fixer returns on its second look (Phase 4, D461)",
  "description": "After every code check passed, the fixer is shown its own change and every place on the ticket's value path its change didn't touch (D458). For each place it answers `fixed` (it changed that place now, with the same fix) or `not-same` (the place doesn't have the flaw it fixed: why, and a line it quotes from that place's code). Code checks every place answered once, a `fixed` place's lines now changed, a `not-same` line found word for word inside that place's lines at the base; any file the look edits is listed in `changes`, and every code check runs again. Edits that fail a check are put back; the green fix stands.",
  "type": "object",
  "required": ["places"],
  "additionalProperties": false,
  "properties": {
    "places": {
      "type": "array", "maxItems": 40,
      "items": {
        "type": "object", "required": ["place", "answer", "why"], "additionalProperties": false,
        "properties": {
          "place": { "description": "The place's id, as your input lists it (V1, V2, …).", "type": "string", "pattern": "^V[0-9]+$" },
          "answer": { "description": "fixed: you changed this place now, because it had the same flaw; not-same: it doesn't have the flaw.", "enum": ["fixed", "not-same"] },
          "why": { "description": "One line: what you changed there, or why it doesn't have the flaw.", "type": "string", "minLength": 10, "maxLength": 400 },
          "line": { "description": "not-same, for a place with a file: one line of that place's code, copied word for word, that shows it doesn't have the flaw.", "type": "string", "minLength": 3, "maxLength": 400 }
        }
      }
    },
    "changes": {
      "description": "Every file you edited on this look, as in your fix's plan (the same fields); empty when you changed nothing.",
      "type": "array", "maxItems": 20,
      "items": {
        "type": "object", "required": ["file", "why"], "additionalProperties": false,
        "properties": {
          "file": { "description": "The file changed, relative to the repo root (the worktree), forward slashes.", "type": "string", "minLength": 1 },
          "point": { "description": "The method, property or type changed, as the code graph names it at the base commit: a graph id, or a name like OrderService.Place declared in that file.", "type": "string", "minLength": 1 },
          "why": {
            "description": "Exactly one cited reason (D344): the ticket's words quoted, an FSD section from the bundle with a quote from it, or a failing test's full name.",
            "type": "object", "required": ["kind"], "additionalProperties": false,
            "properties": {
              "kind": { "enum": ["ticket", "fsd", "test"] },
              "quote": { "type": "string", "minLength": 3, "maxLength": 600 },
              "section": { "type": "string", "minLength": 1 },
              "test": { "type": "string", "minLength": 1 }
            }
          }
        }
      }
    },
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

# The failing test your fix turns green

- `NzbDrone.Api.Test.XbmcMultiEpisodeNfoFixture.should_write_single_xml_declaration_for_multi_episode_nfo` in `src/NzbDrone.Api.Test/XbmcMultiEpisodeNfoFixture.cs`

# Your change (SONB-22)

Passing every check, uncommitted in your current folder:

```diff
diff --git a/src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadata.cs b/src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadata.cs
index d0fd3c23a2..17bbf8a2b4 100644
--- a/src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadata.cs
+++ b/src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadata.cs
@@ -409,7 +409,12 @@ public override MetadataFileResult EpisodeMetadata(Series series, EpisodeFile ep
                 // details.Add(new XElement("director", tvdbEpisode.Directors.FirstOrDefault()));
 
                 using var sw = new Utf8StringWriter();
-                using var xw = XmlWriter.Create(sw, xws);
+                using var xw = XmlWriter.Create(sw, new XmlWriterSettings
+                {
+                    Encoding = xws.Encoding,
+                    Indent = xws.Indent,
+                    OmitXmlDeclaration = xmlResult.Length > 0
+                });
 
                 doc.Add(details);
                 doc.Save(xw);

```

# The places to look at

Where the ticket's value may go (🟡: the graph records calls, not which argument carries what) and your change didn't touch. Answer each.

| place | where | how the value gets there | leaves the app here |
|---|---|---|---|
| V1 `XbmcMetadata._logger` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadata.cs` lines 26–26 | the data the starting point holds |  |
| V2 `LazyLoaded.Value` | `src/NzbDrone.Core/Datastore/LazyLoaded.cs` lines 34–41 | the data the starting point holds |  |
| V3 `ModelBase.Id` | `src/NzbDrone.Core/Datastore/ModelBase.cs` lines 8–8 | the data the starting point holds | is stored in the column `AutoTagging.Id`; is stored in the column `Blocklist.Id`; is stored in the column `Commands.Id`; is stored in the column `Config.Id`; is stored in the column `CustomFilters.Id`; is stored in the column `CustomFormats.Id`; is stored in the column `DelayProfiles.Id`; is stored in the column `DownloadClientStatus.Id`; is stored in the column `DownloadClients.Id`; is stored in the column `DownloadHistory.Id`; is stored in the column `EpisodeFiles.Id`; is stored in the column `Episodes.Id`; is stored in the column `ExtraFiles.Id`; is stored in the column `History.Id`; is stored in the column `ImportListExclusions.Id`; is stored in the column `ImportListItems.Id`; is stored in the column `ImportListStatus.Id`; is stored in the column `ImportLists.Id`; is stored in the column `IndexerStatus.Id`; is stored in the column `Indexers.Id`; is stored in the column `Logs.Id`; is stored in the column `Metadata.Id`; is stored in the column `MetadataFiles.Id`; is stored in the column `NamingConfig.Id`; is stored in the column `NotificationStatus.Id`; is stored in the column `Notifications.Id`; is stored in the column `PendingReleases.Id`; is stored in the column `QualityDefinitions.Id`; is stored in the column `QualityProfiles.Id`; is stored in the column `ReleaseProfiles.Id`; is stored in the column `RemotePathMappings.Id`; is stored in the column `RootFolders.Id`; is stored in the column `SceneMappings.Id`; is stored in the column `ScheduledTasks.Id`; is stored in the column `Series.Id`; is stored in the column `SubtitleFiles.Id`; is stored in the column `Tags.Id`; is stored in the column `UpdateHistory.Id`; is stored in the column `Users.Id` |
| V4 `XbmcMetadataSettings.EpisodeImageThumb` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadataSettings.cs` lines 39–40 | the data the starting point holds |  |
| V5 `XbmcMetadataSettings.EpisodeMetadata` | `src/NzbDrone.Core/Extras/Metadata/Consumers/Xbmc/XbmcMetadataSettings.cs` lines 36–37 | the data the starting point holds |  |
| V6 `MetadataBase.Settings` | `src/NzbDrone.Core/Extras/Metadata/MetadataBase.cs` lines 52–52 | the data the starting point holds |  |
| V7 `MediaCover.CoverType` | `src/NzbDrone.Core/MediaCover/MediaCover.cs` lines 18–18 | the data the starting point holds |  |
| V8 `MediaCover.RemoteUrl` | `src/NzbDrone.Core/MediaCover/MediaCover.cs` lines 20–20 | the data the starting point holds |  |
| V9 `EpisodeFile.Episodes` | `src/NzbDrone.Core/MediaFiles/EpisodeFile.cs` lines 28–28 | the data the starting point holds |  |
| V10 `EpisodeFile.MediaInfo` | `src/NzbDrone.Core/MediaFiles/EpisodeFile.cs` lines 27–27 | the data the starting point holds |  |
| V11 `EpisodeFile.RelativePath` | `src/NzbDrone.Core/MediaFiles/EpisodeFile.cs` lines 17–17 | the data the starting point holds | is stored in the column `EpisodeFiles.RelativePath` |
| V12 `MediaInfoModel.AudioBitrate` | `src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs` lines 44–44 | the data the starting point holds |  |
| V13 `MediaInfoModel.AudioChannels` | `src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs` lines 50–50 | the data the starting point holds |  |
| V14 `MediaInfoModel.AudioLanguages` | `src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs` lines 56–56 | the data the starting point holds |  |
| V15 `MediaInfoModel.Height` | `src/NzbDrone.Core/MediaFiles/MediaInfo/MediaInfoModel.cs` lines 34–34 | the data the starting point holds |  |
| V16 `Episode.AirDate` | `src/NzbDrone.Core/Tv/Episode.cs` lines 24–24 | the data the starting point holds | is stored in the column `Episodes.AirDate` |
| V17 `Episode.AiredAfterSeasonNumber` | `src/NzbDrone.Core/Tv/Episode.cs` lines 32–32 | the data the starting point holds | is stored in the column `Episodes.AiredAfterSeasonNumber` |
| V18 `Episode.AiredBeforeEpisodeNumber` | `src/NzbDrone.Core/Tv/Episode.cs` lines 34–34 | the data the starting point holds | is stored in the column `Episodes.AiredBeforeEpisodeNumber` |
| V19 `Episode.AiredBeforeSeasonNumber` | `src/NzbDrone.Core/Tv/Episode.cs` lines 33–33 | the data the starting point holds | is stored in the column `Episodes.AiredBeforeSeasonNumber` |
| V20 `Episode.EpisodeNumber` | `src/NzbDrone.Core/Tv/Episode.cs` lines 22–22 | the data the starting point holds | is stored in the column `Episodes.EpisodeNumber` |
| V21 `Episode.Overview` | `src/NzbDrone.Core/Tv/Episode.cs` lines 26–26 | the data the starting point holds | is stored in the column `Episodes.Overview` |
| V22 `Episode.SeasonNumber` | `src/NzbDrone.Core/Tv/Episode.cs` lines 21–21 | the data the starting point holds | is stored in the column `Episodes.SeasonNumber` |
| V23 `Episode.Title` | `src/NzbDrone.Core/Tv/Episode.cs` lines 23–23 | the data the starting point holds | is stored in the column `Episodes.Title` |
| V24 `Episode.TvdbId` | `src/NzbDrone.Core/Tv/Episode.cs` lines 19–19 | the data the starting point holds | is stored in the column `Episodes.TvdbId` |
| V25 `Series.Path` | `src/NzbDrone.Core/Tv/Series.cs` lines 48–48 | the data the starting point holds | is stored in the column `Series.Path` |

# Where you work

Your current folder is the worktree, with your fix in it.

| what | command |
|---|---|
| build | `dotnet build 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' -p:SolutionDir=/Users/hohkokyoung/stangent-bench/sonarr/src/ -p:NuGetAudit=false` |
| run tests | `dotnet test 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' …` |
| run tests | `dotnet test --project 'src/NzbDrone.Api.Test/Sonarr.Api.Test.csproj' …` |

# Your limits

- At most 15 turns and $0.5 for this look.
- Edit only files in your current folder; never the failing test, `.stangent/`, `.git/` or `stangent.yaml`. Don't commit.
