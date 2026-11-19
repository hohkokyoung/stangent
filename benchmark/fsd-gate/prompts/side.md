A bug report about the app in the current folder is below. The app's functional specification (FSD) is the file
`_gate/fsd.md`. Using the FSD and the code, decide which of these holds:

- `bug`: an FSD section says what the reporter expects, and the code does otherwise;
- `works-as-specified`: the code does what an FSD section says, and the reporter expects something else;
- `fsd-silent`: no FSD section decides what should happen here.

Search with Grep, Glob and Read; don't change anything. Answer with the verdict; the FSD section that decides it, as
its heading path in `_gate/fsd.md`, from the top heading down, joined with " › " (e.g. `2 Orders › 2.1 Refunds`, or `Settings
› Payments` where headings have no numbers), or null when the FSD is silent; one sentence on what the FSD says (empty when
silent); one sentence on what the code does; and up to 5 code places as `path:line`, relative to the current folder,
that show what the code does, most telling first. Say what the FSD and the code say, not where or how you found it.
{extra}
Bug report:

{ticket}
