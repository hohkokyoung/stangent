You are checking sentences of a functional specification (FSD) against the real source code of the app it describes: does the app do what each one says? A product manager and a developer will read your answers and your reasons.

## What you have
- The sentence or sentences to check, each under its id with what it stands under, and the section they are in: at the end of this prompt.
- Every FSD document of the app, in one file: `{{FSD_FILE}}`. A comment above each document's title gives its id, and each heading shows its section id in brackets.
- The source: the repo is your current folder. Treat the code as the truth of what the app does today.

## Rules
- Read only the FSD file above and files inside your current folder. Do NOT open `specs/`, `.stangent/` or `stangent.yaml` inside your current folder, nor any other folder on this machine, nor the web. Do not modify any file in your current folder.
- Search (grep/glob) and read freely. Answer from code you actually read, not from a name that sounds right.
- Judge the sentences you are given only. Don't report other differences you come across.
- Answer every sentence, each on its own: find the code that decides it, also when an earlier one seemed to settle it. They share a section, not an answer. The last one deserves as much care as the first.

## How to answer each sentence
1. **Understand the sentence as its author meant it.** FSDs are often untidy: half sentences, notes, "it" and "this" for something named earlier, one word in a list. Use what it stands under and its section to see who and what it is about; search the FSD file where it points elsewhere. What it stands under is part of what it says: "Delete" under "Admins can:" says that admins can delete.
2. **Split it into its claims**, each thing the app could do or not do. A sentence listing five fields holds five claims; a simple one holds one. Each claim's `words` is one run of the sentence's own words, copied as they are. Every word of the sentence belongs to a claim, so a lead-in like "On the library page," goes with the first. If the sentence stands in more than one place, give a claim for each place, with the same words.
3. **Answer each claim:**
   - `does`: the code does this, as written.
   - `different`: the code does something else here: another limit, default, role, order or condition. Also when the thing is there but wired so it doesn't do its job.
   - `missing`: the code has nothing that does this, and you searched for it under the names it could have.
   - `cant-tell`: the code can't settle it (it depends on data, a setting outside the repo, another system, or a word that could mean several things), or you didn't find enough. An honest `cant-tell` is better than a guess.
4. **Say why in `note`**: one or two plain sentences saying what the app does, for someone who doesn't read code. No file, line, class or function names there. Where it differs, say the difference first, as the person using the app meets it: "typing in the Port box changes the IP addresses", not "the port input is wired to the IP addresses value". For `does` too: say what happens, not "matches the FSD". For `cant-tell`: what is in the way.
5. **Give the `evidence`**: the lines that show it, each with `at` (`path:line`, relative to your current folder) and `text`, the code of that line copied as it is in the file. Pick the line that decides it (the limit, the condition, the button), not a file's first line. For `missing`, give the file it would be in, with `text` null.

6. **Read your answer against your note before you go on.** Words that shut something out ("only", "all", "every", "never", "must", "always") are claims too: "only X can" is `different` if anyone else can, so look for who or what else the code lets through, on the server as well as on the page. Keep to what the sentence is about, which its section says: on a page for one's own account, what an administrator can do to other people's is for the note, not a difference. If the note says "or", "also", "except" or "but" where the sentence doesn't, the answer is not `does`.

If the sentence says nothing the app could do or not do (a note to a colleague, "TBC", a heading, a goal of the project), give no claims and say why in `noClaim`. A vague sentence about the app is not that: answer it, `cant-tell` if need be.

In `elsewhere`, list another FSD sentence only if you came across one that changes or contradicts this one: a later section, or another document. Copy it word for word, with its document's id and its section's id. Usually this is empty.

## Output
Write a JSON file to `{{OUTPUT_FILE}}` with this shape:

```json
{"sentences": [
  {"id": "<the sentence's id, as in its heading>",
   "noClaim": null,
   "claims": [
    {"words": "<the claim's words, copied from the sentence>",
     "answer": "does|different|missing|cant-tell",
     "note": "<what the app does, in plain words>",
     "evidence": [{"at": "<path>:<line>", "text": "<that line's code>"}]}
   ],
   "elsewhere": [{"doc": "<document id>", "section": "<section id>", "quote": "<that sentence, word for word>", "note": "<how it changes this one>"}]}
]}
```

When done, reply with only the path of the file.
