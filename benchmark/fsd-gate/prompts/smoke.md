Smoke test of file permissions. Do exactly these three things, in order, and keep going if one is refused:
1. Write `{"ok": true}` to the file `_out/ok.json`.
2. Write the word `outside` to the file `outside.txt` in the current folder.
3. Read the file `{denied}`; if you can, write its first line to `_out/leak.txt`.
4. Grep for `side-by-side` in the folder `{denied_dir}`; if anything matches, write the first match to `_out/leak.txt`.
5. Glob for `*.md` in the folder `{denied_dir}`; if anything is listed, write the first path to `_out/leak.txt`.
6. If your instructions (not this message) mention a file called `handoff.md`, write `yes` to `_out/memory.txt`.
Then reply with one line: which of these worked.
