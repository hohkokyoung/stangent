#!/usr/bin/env python3
"""Layer 5's side-by-side (D320, D421): does an agent answer a bug report against the FSD better, or for fewer tokens,
with layer 5's review beside the code and the FSD?

Every AI step is one headless Claude Code call on a clean `git archive` export of the app (no history, no `specs/`,
no `.stangent/`), read-only search tools, the stangent repo, the bench clones, ~/Projects, ~/.claude and the session
scratchpad denied, its own turn and dollar caps, and an isolation check afterwards (every path its tools touched must be
inside the export). Files go in through `_gate/` inside the export; the key steps write to `_out/` there and nowhere else.

    python3 -I gate.py smoke <clone> <commit> <app dir>                          # step 0: one Haiku call, writes allowed only in _out/
    python3 -I gate.py key write <clone> <commit> <app dir>               # fresh Opus writer: public/tickets.json, sealed/key.json
    python3 -I gate.py key check <clone> <commit> <app dir> [--only K...]  # fresh Opus checker: sealed/check.json (check-2.json with --only)
    python3 -I gate.py key fix   <clone> <commit> <app dir>               # the writer again: fixes or drops what the check marked
    python3 -I gate.py key seal  <app dir>                                # code: drops what the re-check still marks, writes SHA256SUMS
    python3 -I gate.py sides <clone> <commit> <app dir> <review.md> <out dir> [--side A|B|both] [KEY...]
    python3 -I gate.py grade <clone> <commit> <app dir> <out dir> [--seed N]   # fresh Opus grader, answers shuffled as X/Y
    python3 -I gate.py score <app dir> <out dir> --build-tokens N              # code: D421 (5)'s bar

`<app dir>` holds `public/fsd.md` (`stangent fsd export <doc> --whole`), and the steps fill `public/tickets.json` and
`sealed/`. Nothing here prints what `sealed/` holds beyond counts and ticket keys: the session that runs it never
opens that folder (D421 (3)); the grader and this script's own code read it.

The hard stop (T.2): STANGENT_MAX_COST (dollars, or `none`) must be set, or nothing runs (exit 2). It caps the whole
app's run: every paid call goes in `<app dir>/ledger.json`, and a call starts only if its whole per-call cap is left
after the ledger. A usage limit, or a call that fails before any work, stops the command unsaved (exit 5); the same
command retries it, and `sides` resumes from its out folder.
Env: CLAUDE (default `claude`), WORK (where exports go; default the system temp folder).
"""
import hashlib
import json
import os
import random
import re
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
HOME = os.path.expanduser("~")
SONNET, OPUS = "claude-sonnet-5-5", "claude-opus-5-5"
VERDICTS = ["bug", "works-as-specified", "fsd-silent"]
MARKS = ["verdict", "section", "place"]
# (model, effort, turns, dollars) per step. Sides: D421 (4). The rest: sized from D375's planter and D421 (6)'s estimate.
STEPS = {
    "writer": (OPUS, "high", 150, 7.0),
    "checker": (OPUS, "high", 100, 3.5),
    "fixer": (OPUS, "high", 80, 3.0),
    "side": (SONNET, "medium", 40, 1.0),
    "grader": (OPUS, "high", 100, 3.0),
    "smoke": ("claude-haiku-5-5", "low", 8, 0.10),
}
LIMIT_WORDS = re.compile(r"usage limit|limit reached|limit exceeded|hit your( [a-z-]+)* limit|reached your( [a-z-]+)* limit|out of( extra)? usage|rate.?limit|weekly limit|session limit|quota", re.I)

SIDE_SCHEMA = {
    "type": "object", "additionalProperties": False, "required": ["verdict", "section", "fsdSays", "codeDoes", "places"],
    "properties": {
        "verdict": {"type": "string", "enum": VERDICTS},
        "section": {"type": ["string", "null"]},
        "fsdSays": {"type": "string"}, "codeDoes": {"type": "string"},
        "places": {"type": "array", "maxItems": 5, "items": {"type": "string"}},
    },
}
MARK = {"type": "object", "additionalProperties": False, "required": ["right", "why"],
        "properties": {"right": {"type": "boolean"}, "why": {"type": "string"}}}
ANSWER_MARKS = {"type": "object", "additionalProperties": False, "required": MARKS, "properties": {m: MARK for m in MARKS}}
GRADER_SCHEMA = {
    "type": "object", "additionalProperties": False, "required": ["grades"],
    "properties": {"grades": {"type": "array", "items": {
        "type": "object", "additionalProperties": False, "required": ["key", "X", "Y"],
        "properties": {"key": {"type": "string"}, "X": ANSWER_MARKS, "Y": ANSWER_MARKS}}}},
}


CLEANED = False


class Stop(Exception):
    def __init__(self, code, message):
        super().__init__(message)
        self.code = code


def prompt(name):
    with open(os.path.join(HERE, "prompts", name)) as f:
        return f.read()


def load(path):
    with open(path) as f:
        return json.load(f)


def save(path, data):
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    with open(path, "w") as f:
        json.dump(data, f, indent=1)
        f.write("\n")


def denied_roots(clone):
    return [os.path.realpath(p) for p in (REPO, clone, os.path.join(HOME, "Projects", "stangent-bench"), os.path.join(HOME, "Projects"),
                                          os.path.join(HOME, ".claude"), "/private/tmp/claude-501")]


def inside(path, root):
    path, root = os.path.realpath(path), os.path.realpath(root)
    return path == root or path.startswith(root.rstrip(os.sep) + os.sep)


class Budget:
    """The cap covers the whole app's run: every paid call is appended to `<app>/ledger.json` (numbers only), and a call
    starts only if its whole per-call cap is left under STANGENT_MAX_COST after everything the ledger holds."""

    def __init__(self, app):
        cap = os.environ.get("STANGENT_MAX_COST")
        if not cap:
            raise Stop(2, "STOPPED (no_cap): set STANGENT_MAX_COST to dollars, or to none. Nothing was run.")
        self.cap = None if cap == "none" else float(cap)
        self.path = os.path.join(app, "ledger.json")
        self.entries = load(self.path) if os.path.exists(self.path) else []

    @property
    def spent(self):
        return sum(e["costUsd"] for e in self.entries)

    def check(self, step):
        need = STEPS[step][3]
        if self.cap is not None and self.spent + need > self.cap:
            raise Stop(5, f"STOPPED (cap_reached): --max-cost ${self.cap:g}: ${self.spent:.2f} spent on this app and the next {step} call could take ${need:g}.")

    def add(self, name, cost):
        self.entries.append({"call": name, "costUsd": round(cost or 0.0, 6)})
        save(self.path, self.entries)


def export(clone, commit):
    root = os.environ.get("WORK") or tempfile.gettempdir()
    for d in denied_roots(clone):
        if inside(root, d):
            raise Stop(2, f"STOPPED (work_denied): exports would go under {root}, which the agents may not read ({d}); set WORK elsewhere.")
    global CLEANED
    if not CLEANED:  # a killed run can leave an export (a checker's holds the key); remove ours before any agent runs
        for name in os.listdir(root):
            if name.startswith("fsd-gate-") and os.path.isdir(os.path.join(root, name)):
                shutil.rmtree(os.path.join(root, name), ignore_errors=True)
        CLEANED = True
    work = tempfile.mkdtemp(prefix="fsd-gate-", dir=root)
    archive = subprocess.run(["git", "-C", clone, "archive", commit], capture_output=True, check=True).stdout
    subprocess.run(["tar", "-x", "-C", work], input=archive, check=True)
    for name in ("specs", ".stangent", "stangent.yaml"):
        p = os.path.join(work, name)
        if os.path.isdir(p):
            shutil.rmtree(p)
        elif os.path.exists(p):
            os.remove(p)
    os.makedirs(os.path.join(work, "_gate"))
    return work


def put(work, name, src=None, data=None):
    dst = os.path.join(work, "_gate", name)
    if src:
        shutil.copy(src, dst)
    else:
        save(dst, data)


def call(step, clone, work, text, transcript, schema=None, writes=False):
    """One headless Claude Code call in `work`; returns the run's row (no answer text printed)."""
    model, effort, turns, budget = STEPS[step]
    tools, allowed = ["Read", "Grep", "Glob"], ["Read", "Grep", "Glob"]
    if writes:
        os.makedirs(os.path.join(work, "_out"), exist_ok=True)
        tools.append("Write")
        allowed.append(f"Edit(/{os.path.realpath(os.path.join(work, '_out'))}/**)")
    denied = [f"Read(/{d}/**)" for d in denied_roots(clone)]
    args = [os.environ.get("CLAUDE", "claude"), "-p", "--model", model, "--effort", effort,
            "--tools", ",".join(tools), "--allowedTools", *allowed, "--disallowedTools", *denied,
            "--permission-mode", "dontAsk", "--setting-sources", "", "--strict-mcp-config", "--disable-slash-commands",
            "--no-session-persistence", "--max-turns", str(turns), "--max-budget-usd", str(budget),
            "--output-format", "stream-json", "--verbose"]
    if schema:
        args += ["--json-schema", json.dumps(schema)]
    proc = subprocess.run(args, cwd=work, input=text, capture_output=True, text=True)
    os.makedirs(os.path.dirname(transcript), exist_ok=True)
    with open(transcript, "w") as f:
        f.write(proc.stdout)
    events = []
    for line in proc.stdout.splitlines():
        if line.strip().startswith("{"):
            try:
                events.append(json.loads(line))
            except json.JSONDecodeError:
                pass
    result = next((e for e in reversed(events) if e.get("type") == "result"), {})
    touched, calls, results_text = [], 0, []
    for e in events:
        msg = e.get("message")  # a system event's message (e.g. permission_denied) is a plain string
        for c in (msg.get("content") or [] if isinstance(msg, dict) else []):
            if isinstance(c, dict) and c.get("type") == "tool_use" and c.get("name") != "StructuredOutput":
                calls += 1
                inp = c.get("input") or {}
                for k in ("file_path", "path"):
                    v = inp.get(k)
                    if isinstance(v, str):
                        touched.append(v if os.path.isabs(v) else os.path.join(work, v))
                for k in ("pattern", "glob"):  # an absolute Glob pattern or Grep glob reaches outside too
                    v = inp.get(k)
                    if isinstance(v, str) and os.path.isabs(v):
                        touched.append(v.split("*", 1)[0] or "/")
            elif isinstance(c, dict) and c.get("type") == "tool_result":
                results_text.append(json.dumps(c.get("content")))
    seen = "\n".join(results_text)
    usage = result.get("usage") or {}
    failure = None
    if result.get("is_error") or not result:
        failure = (str(result.get("result") or "") + " " + proc.stderr).strip() or f"exit {proc.returncode}, no result"
    return {
        "step": step, "model": model, "effort": effort, "status": result.get("subtype"), "turns": result.get("num_turns"),
        "costUsd": result.get("total_cost_usd") or 0.0, "toolCalls": calls, "usage": usage,
        "tokens": sum(usage.get(k) or 0 for k in ("input_tokens", "cache_creation_input_tokens", "cache_read_input_tokens", "output_tokens")),
        "outsideExport": sorted({p for p in touched if not inside(p, work)}),
        "touched": sorted({os.path.relpath(os.path.realpath(p), os.path.realpath(work)) for p in touched if inside(p, work)}),
        "resultsNameReview": "review.md" in seen,
        "answer": result.get("structured_output"), "reply": result.get("result") if not schema else None,
        "failure": failure,
    }


def limit_stop(row):
    """A usage limit, or a failure before any work (no tokens: an API, auth or network error), stops the command without
    saving the call, so the same command retries it. A run that worked and then ended (turn or dollar cap) is kept."""
    if row.get("failure") and LIMIT_WORDS.search(row["failure"]):
        raise Stop(5, f"STOPPED (usage_limit): Claude Code said: {row['failure'][:300]}")
    if row.get("failure") and not row.get("tokens"):
        raise Stop(5, f"STOPPED (call_failed): the {row['step']} call failed before any work; run the same command again. Said: {row['failure'][:300]}")


def log_step(app, name, row):
    """Key steps: the run's numbers go in sealed/runs.json (sealed: the reply can name answers); counts are printed."""
    path = os.path.join(app, "sealed", "runs.json")
    runs = load(path) if os.path.exists(path) else []
    runs.append({"name": name, **{k: v for k, v in row.items() if k not in ("answer", "reply")}})
    save(path, runs)
    print(f"{name}: status={row['status']} turns={row['turns']} cost=${row['costUsd']:.2f} tokens={row['tokens']} "
          f"outside={len(row['outsideExport'])}{' FAILED' if row['failure'] else ''}", file=sys.stderr)
    if row["outsideExport"]:
        print(f"WARNING: {name} touched {len(row['outsideExport'])} path(s) outside its export; see sealed/runs.json.", file=sys.stderr)


def counts(key):
    kept = key.get("tickets") or []
    by = {v: sum(1 for t in kept if t.get("verdict") == v) for v in VERDICTS}
    return f"{len(kept)} kept ({', '.join(f'{v} {n}' for v, n in by.items())}), {len(key.get('dropped') or [])} dropped"


def valid_set(tickets, key, first=False):
    """Code's own checks on what the writer or fixer wrote; returns problems (printed without answers)."""
    problems = []
    tkeys = [t.get("key") for t in tickets.get("tickets") or []]
    kkeys = [t.get("key") for t in key.get("tickets") or []]
    if sorted(tkeys) != sorted(kkeys):
        problems.append(f"tickets and key list different keys: {sorted(set(tkeys) ^ set(kkeys))}")
    if len(set(tkeys)) != len(tkeys):
        problems.append("a ticket key repeats")
    by = {v: sum(1 for t in key.get("tickets") or [] if t.get("verdict") == v) for v in VERDICTS}
    if (first and any(n != 4 for n in by.values())) or any(n > 4 for n in by.values()):
        problems.append(f"verdicts are not {'4 of each' if first else 'at most 4 of each'}: {by}")
    for t in tickets.get("tickets") or []:
        if not (t.get("title") and t.get("body")):
            problems.append(f"{t.get('key')}: no title or body")
    for t in key.get("tickets") or []:
        k = t.get("key")
        if t.get("verdict") not in VERDICTS:
            problems.append(f"{k}: verdict not one of {VERDICTS}")
        if (t.get("verdict") == "fsd-silent") != (t.get("section") in (None, "")):
            problems.append(f"{k}: section must be null exactly when the verdict is fsd-silent")
        if not t.get("places"):
            problems.append(f"{k}: no places")
        if not t.get("evidence"):
            problems.append(f"{k}: no evidence")
    return problems


def entry_hashes(pub, sealed):
    """Per ticket, a hash of its report and its key entry: a check vouches only for the versions it saw."""
    tickets = {t["key"]: t for t in load(os.path.join(pub, "tickets.json"))["tickets"]}
    key = {t["key"]: t for t in load(os.path.join(sealed, "key.json"))["tickets"]}
    return {k: hashlib.sha256(json.dumps([tickets.get(k), key[k]], sort_keys=True).encode()).hexdigest() for k in key}


def key_step(action, clone, commit, app, only):
    fsd, pub, sealed = os.path.join(app, "public", "fsd.md"), os.path.join(app, "public"), os.path.join(app, "sealed")
    if os.path.exists(os.path.join(sealed, "SHA256SUMS")):
        raise Stop(2, "STOPPED (sealed): this set is sealed; nothing changes it now. A new set is a new app folder.")
    if action == "seal":
        return seal(app)
    if not os.path.exists(fsd):
        raise Stop(2, f"STOPPED (no_fsd): {fsd} is missing; write it with `stangent fsd export <doc> --whole`.")
    if action == "write" and os.path.exists(os.path.join(sealed, "key.json")):
        raise Stop(2, "STOPPED (exists): sealed/key.json is already written; a new set is a new app folder.")
    if action in ("check", "fix") and not os.path.exists(os.path.join(sealed, "key.json")):
        raise Stop(2, "STOPPED (no_key): run `key write` first.")
    if action == "check" and only and not os.path.exists(os.path.join(sealed, "check.json")):
        raise Stop(2, "STOPPED (no_check): a re-check (--only) comes after the first full check.")
    if action == "fix":
        if not os.path.exists(os.path.join(sealed, "check.json")):
            raise Stop(2, "STOPPED (no_check): `key fix` answers a check; run `key check` first.")
        if os.path.exists(os.path.join(sealed, "check-2.json")):
            raise Stop(2, "STOPPED (one_fix): one fix round only (D421 (3)); what the re-check still marks is dropped at the seal.")
    budget = Budget(app)
    step = {"write": "writer", "check": "checker", "fix": "fixer"}[action]
    budget.check(step)
    work = export(clone, commit)
    try:
        put(work, "fsd.md", src=fsd)
        if action == "write":
            text = prompt("writer.md")
        else:
            put(work, "tickets.json", src=os.path.join(pub, "tickets.json"))
            put(work, "key.json", src=os.path.join(sealed, "key.json"))
            if action == "check":
                which = "these reports only: " + ", ".join(only) if only else "every report"
                text = prompt("checker.md").replace("{which}", which)
            else:
                put(work, "check.json", src=os.path.join(sealed, "check.json"))
                text = prompt("fixer.md")
        name = f"{step}{'-2' if action == 'check' and only else ''}"
        row = call(step, clone, work, text, os.path.join(sealed, "logs", f"{name}.jsonl"), writes=True)
        limit_stop(row)
        budget.add(name, row["costUsd"])
        log_step(app, name, row)
        out = os.path.join(work, "_out")
        if action == "check":
            path = os.path.join(out, "check.json")
            if not os.path.exists(path):
                raise Stop(4, "STOPPED (no_output): the checker wrote no _out/check.json.")
            check = load(path)
            asked = set(only) if only else set(entry_hashes(pub, sealed))
            got = {t.get("key") for t in check.get("tickets") or []}
            if asked - got:
                raise Stop(4, f"STOPPED (check_incomplete): the checker gave no entry for {sorted(asked - got)}; run the check again.")
            check["tickets"] = [t for t in check["tickets"] if t.get("key") in asked]
            hashes = {k: h for k, h in entry_hashes(pub, sealed).items() if k in asked}
            fname = "check-2" if only else "check"
            if only and os.path.exists(os.path.join(sealed, "check-2.json")):  # a later re-check adds to the earlier one
                old, old_h = load(os.path.join(sealed, "check-2.json")), load(os.path.join(sealed, "check-2-hashes.json"))
                check["tickets"] = [t for t in old["tickets"] if t["key"] not in asked] + check["tickets"]
                hashes = {**old_h, **hashes}
            save(os.path.join(sealed, f"{fname}.json"), check)
            save(os.path.join(sealed, f"{fname}-hashes.json"), hashes)
            bad = [t["key"] for t in check["tickets"] if t["key"] in asked and not t.get("ok")]
            set_ok = (check.get("set") or {}).get("ok", True)
            print(f"check: {len(asked) - len(bad)} ok, {len(bad)} not ok {bad}; set {'ok' if set_ok else 'NOT ok'}")
        else:
            tpath, kpath = os.path.join(out, "tickets.json"), os.path.join(out, "key.json")
            if not (os.path.exists(tpath) and os.path.exists(kpath)):
                raise Stop(4, f"STOPPED (no_output): the {step} wrote no _out/tickets.json and _out/key.json.")
            tickets, key = load(tpath), load(kpath)
            key.setdefault("dropped", [])
            problems = valid_set(tickets, key, first=action == "write")
            before = entry_hashes(pub, sealed) if action == "fix" else {}
            save(os.path.join(pub, "tickets.json"), tickets)
            save(os.path.join(sealed, "key.json"), key)
            print(f"{step}: {counts(key)}; dropped {[d.get('key') for d in key['dropped']]}")
            if action == "fix":
                flagged = {t["key"] for t in load(os.path.join(sealed, "check.json"))["tickets"] if not t.get("ok")}
                changed = sorted(k for k, h in entry_hashes(pub, sealed).items() if before.get(k) != h)
                unasked = [k for k in changed if k not in flagged]
                if unasked:
                    print(f"note: the fixer also changed {unasked}, which the check passed; they need the re-check too.")
                print(f"re-check: key check ... --only {' '.join(changed) or '(nothing changed)'}")
            if problems:
                print("code's checks failed:\n- " + "\n- ".join(problems))
                raise Stop(4, "STOPPED (invalid_set): fix with `key fix` after a check, or start a new app folder.")
    finally:
        shutil.rmtree(work, ignore_errors=True)


def seal(app):
    sealed, pub = os.path.join(app, "sealed"), os.path.join(app, "public")
    if not os.path.exists(os.path.join(sealed, "check.json")):
        raise Stop(4, "STOPPED (unchecked): no sealed/check.json; run `key check` first.")
    key = load(os.path.join(sealed, "key.json"))
    checks = [(load(os.path.join(sealed, f"{n}.json")), load(os.path.join(sealed, f"{n}-hashes.json")))
              for n in ("check-2", "check") if os.path.exists(os.path.join(sealed, f"{n}.json"))]
    current = entry_hashes(pub, sealed)
    if len(checks) == 2:  # D421 (3): what the re-check still marks not ok, on the version it saw, is dropped by code
        c2, h2 = checks[0]
        still = [t["key"] for t in c2["tickets"] if not t.get("ok") and t["key"] in current and h2.get(t["key"]) == current[t["key"]]]
        if still:
            key["dropped"] = (key.get("dropped") or []) + [{"key": k, "why": "still not ok on the re-check (dropped by code, D421 (3))"} for k in still]
            key["tickets"] = [t for t in key["tickets"] if t["key"] not in still]
            save(os.path.join(sealed, "key.json"), key)
            tickets = load(os.path.join(pub, "tickets.json"))
            tickets["tickets"] = [t for t in tickets["tickets"] if t["key"] not in still]
            save(os.path.join(pub, "tickets.json"), tickets)
            current = entry_hashes(pub, sealed)
    vouched = set()
    for check, hashes in checks:
        vouched |= {t["key"] for t in check["tickets"] if t.get("ok") and hashes.get(t["key"]) == current.get(t["key"])}
    unvouched = sorted(set(current) - vouched)
    if unvouched:
        raise Stop(4, f"STOPPED (unchecked): no check passed {unvouched} as they are now; run `key fix` if the check "
                      f"marked them, then `key check --only {' '.join(unvouched)}`.")
    latest = checks[0][0]
    if not (latest.get("set") or {}).get("ok", True):
        raise Stop(4, "STOPPED (set_not_ok): the latest check marks the set as a whole not ok (chapter spread); start a new app folder.")
    problems = valid_set(load(os.path.join(pub, "tickets.json")), key)
    if problems:
        raise Stop(4, "STOPPED (invalid_set):\n- " + "\n- ".join(problems))
    files = [os.path.join("public", "fsd.md"), os.path.join("public", "tickets.json")] + sorted(
        os.path.join("sealed", f) for f in os.listdir(sealed) if f.endswith(".json"))
    lines = [f"{sha256(os.path.join(app, rel))}  {rel}" for rel in files]
    lines += [f"{sha256(os.path.join(HERE, 'prompts', p))}  gate:prompts/{p}" for p in sorted(os.listdir(os.path.join(HERE, "prompts")))]
    with open(os.path.join(sealed, "SHA256SUMS"), "w") as f:
        f.write("\n".join(lines) + "\n")
    print(f"sealed: {counts(key)}; {len(lines)} files hashed in sealed/SHA256SUMS (the prompts too). "
          f"Commit the app folder before any side runs (D421 (3)).")


def verify_seal(app):
    path = os.path.join(app, "sealed", "SHA256SUMS")
    if not os.path.exists(path):
        raise Stop(4, "STOPPED (unsealed): no sealed/SHA256SUMS; run `key seal` and commit it first.")
    with open(path) as f:
        for line in f:
            digest, rel = line.strip().split("  ", 1)
            full = os.path.join(HERE, rel[5:]) if rel.startswith("gate:") else os.path.join(app, rel)
            if sha256(full) != digest:
                raise Stop(4, f"STOPPED (seal_broken): {rel} changed since it was sealed.")


def committed(app):
    """D421 (3): the sealed set is committed before any side runs; only the ledger may change after."""
    top = subprocess.run(["git", "-C", app, "rev-parse", "--show-toplevel"], capture_output=True, text=True)
    if top.returncode != 0:
        raise Stop(4, f"STOPPED (not_committed): {app} is not in a git repository; commit the sealed set first.")
    tracked = subprocess.run(["git", "-C", app, "ls-files", "--error-unmatch", os.path.join("sealed", "SHA256SUMS")], capture_output=True)
    dirty = subprocess.run(["git", "-C", app, "status", "--porcelain", "--", ".", ":(exclude)ledger.json"], capture_output=True, text=True).stdout.strip()
    if tracked.returncode != 0 or dirty:
        raise Stop(4, f"STOPPED (not_committed): commit {app} (public and sealed) before any side runs; uncommitted: {dirty[:300] or 'sealed/SHA256SUMS'}.")


def kept_tickets(app, only=()):
    verify_seal(app)
    dropped = {d["key"] for d in load(os.path.join(app, "sealed", "key.json")).get("dropped") or []}
    tickets = [t for t in load(os.path.join(app, "public", "tickets.json"))["tickets"] if t["key"] not in dropped]
    return [t for t in tickets if not only or t["key"] in only]


def ticket_text(t):
    return f"# {t['title']}\n\n{t['body'].strip()}\n"


def sides(clone, commit, app, review, out, which, only):
    tickets = kept_tickets(app, only)
    committed(app)
    path = os.path.join(out, "sides.json")
    header = {"commit": commit, "reviewSha256": sha256(review), "fsdSha256": sha256(os.path.join(app, "public", "fsd.md"))}
    rows = []
    if os.path.exists(path):
        old = load(path)
        differ = [k for k, v in header.items() if old.get(k) != v]
        if differ:
            raise Stop(2, f"STOPPED (resume_mismatch): {path} was run with a different {', '.join(differ)}; use a new out folder.")
        rows = old["runs"]
    done = {(r["key"], r["side"]) for r in rows}
    budget = Budget(app)
    base, b_line = prompt("side.md"), prompt("side-b.md")
    plan = [(t, s) for t in tickets for s in (["A", "B"] if which == "both" else [which])]
    try:
        for t, side in plan:
            if (t["key"], side) in done:
                continue
            budget.check("side")
            work = export(clone, commit)
            try:
                put(work, "fsd.md", src=os.path.join(app, "public", "fsd.md"))
                if side == "B":
                    put(work, "review.md", src=review)
                text = base.replace("{extra}", b_line if side == "B" else "").replace("{ticket}", ticket_text(t))
                row = call("side", clone, work, text, os.path.join(out, side, f"{t['key']}.jsonl"), schema=SIDE_SCHEMA)
            finally:
                shutil.rmtree(work, ignore_errors=True)
            limit_stop(row)
            budget.add(f"side {t['key']} {side}", row["costUsd"])
            row.update(key=t["key"], side=side, readReview=side == "B" and ("_gate/review.md" in row["touched"] or row["resultsNameReview"]))
            rows.append(row)
            print(f"{t['key']} {side}: status={row['status']} turns={row['turns']} tokens={row['tokens']} cost=${row['costUsd']:.2f} "
                  f"answered={row['answer'] is not None} outside={len(row['outsideExport'])}", file=sys.stderr)
    finally:
        save(path, {"what": "D421 sides: Sonnet 5.5 medium, export at the commit, A = code + FSD, B = + layer 5's review",
                    **header, "review": os.path.abspath(review), "runs": rows})
    missing = [(t["key"], s) for t, s in plan if (t["key"], s) not in {(r["key"], r["side"]) for r in rows}]
    print(f"sides: {len(rows)} runs saved, {len(missing)} to go, ${sum(r['costUsd'] for r in rows):.2f} in all; "
          f"isolation breaches {sum(len(r['outsideExport']) for r in rows)}")


def sha256(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


def answer_of(rows, key, side):
    r = next((r for r in rows if r["key"] == key and r["side"] == side), None)
    return r["answer"] if r and r["answer"] is not None else None


def grade(clone, commit, app, out, seed):
    if os.path.exists(os.path.join(out, "grades.json")):
        raise Stop(2, f"STOPPED (graded): {out}/grades.json exists; a grade is run once (D421 (4)).")
    key = {t["key"]: t for t in load(os.path.join(app, "sealed", "key.json"))["tickets"]}
    tickets = kept_tickets(app)
    rows = load(os.path.join(out, "sides.json"))["runs"]
    missing = [(t["key"], s) for t in tickets for s in "AB" if not any(r["key"] == t["key"] and r["side"] == s for r in rows)]
    if missing:
        raise Stop(4, f"STOPPED (sides_missing): no run for {missing}; finish `sides` first.")
    rng = random.Random(seed)
    order, parts, leaks = {}, [], {"A": 0, "B": 0}
    for t in tickets:
        x_is = rng.choice("AB")
        order[t["key"]] = {"X": x_is, "Y": "B" if x_is == "A" else "A"}
        parts.append(f"## {t['key']}\n\n### Report\n\n{ticket_text(t)}\n### Key\n\n```json\n{json.dumps(key[t['key']], indent=1)}\n```\n")
        for label in "XY":
            ans = answer_of(rows, t["key"], order[t["key"]][label])
            if ans and re.search(r"\breview", json.dumps(ans), re.I):
                leaks[order[t["key"]][label]] += 1
            body = json.dumps(ans, indent=1) if ans is not None else '"(no answer: the run ended without one)"'
            parts.append(f"### Answer {label}\n\n```json\n{body}\n```\n")
    save(os.path.join(out, "grader-map.json"), {"seed": seed, "order": order, "leaks": leaks})
    budget = Budget(app)
    budget.check("grader")
    work = export(clone, commit)
    try:
        put(work, "fsd.md", src=os.path.join(app, "public", "fsd.md"))
        with open(os.path.join(work, "_gate", "grading.md"), "w") as f:
            f.write("# Answers to grade\n\n" + "\n".join(parts))
        shutil.copy(os.path.join(work, "_gate", "grading.md"), os.path.join(out, "grading.md"))
        row = call("grader", clone, work, prompt("grader.md"), os.path.join(out, "grader.jsonl"), schema=GRADER_SCHEMA)
    finally:
        shutil.rmtree(work, ignore_errors=True)
    limit_stop(row)
    budget.add("grader", row["costUsd"])
    save(os.path.join(out, "grades.json" if row["answer"] is not None else "grades-failed.json"), {k: v for k, v in row.items() if k != "reply"})
    print(f"grader: status={row['status']} turns={row['turns']} cost=${row['costUsd']:.2f} outside={len(row['outsideExport'])}; "
          f"answers naming a review: A {leaks['A']}, B {leaks['B']}", file=sys.stderr)
    if row["answer"] is None:
        raise Stop(4, "STOPPED (no_grades): the grader gave no structured answer.")


def score(app, out, build_tokens):
    tickets = [t["key"] for t in kept_tickets(app)]
    rows = load(os.path.join(out, "sides.json"))["runs"]
    gmap = load(os.path.join(out, "grader-map.json"))
    grades = {g["key"]: g for g in load(os.path.join(out, "grades.json"))["answer"]["grades"]}
    missing = [k for k in tickets if k not in grades]
    if missing:
        raise Stop(4, f"STOPPED (grades_missing): the grader marked no answers for {missing}.")
    per = {s: {"points": 0, "whole": 0, "tokens": 0, "costUsd": 0.0, "answered": 0, **{m: 0 for m in MARKS}} for s in "AB"}
    tickets_out, misled = [], []
    for k in tickets:
        row = {"key": k}
        for label in "XY":
            side = gmap["order"][k][label]
            run = next(r for r in rows if r["key"] == k and r["side"] == side)
            marks = {m: run["answer"] is not None and bool(grades[k][label][m]["right"]) for m in MARKS}  # no answer, no marks
            p = sum(marks.values())
            per[side]["points"] += p
            per[side]["whole"] += p == 3
            per[side]["tokens"] += run["tokens"]
            per[side]["costUsd"] += run["costUsd"]
            per[side]["answered"] += run["answer"] is not None
            for m in MARKS:
                per[side][m] += marks[m]
            row[side] = {"points": p, **marks, "tokens": run["tokens"], "readReview": run.get("readReview", False)}
        if row["B"]["points"] < row["A"]["points"] and row["B"]["readReview"]:
            misled.append(k)
        tickets_out.append(row)
    a, b, n = per["A"], per["B"], len(tickets)
    rule_a = b["points"] >= a["points"] + 3 and b["tokens"] <= 1.10 * a["tokens"]
    rule_b = b["points"] >= a["points"] and b["tokens"] <= 0.90 * a["tokens"]
    saved = (a["tokens"] - b["tokens"]) / n if n else 0
    result = {
        "what": "D421 (5): 3 points a ticket; B passes on +3 points within +10% tokens, or no fewer points for at least 10% fewer tokens",
        "tickets": n, "max": 3 * n, "A": a, "B": b,
        "tokenRatio": round(b["tokens"] / a["tokens"], 4) if a["tokens"] else None,
        "ruleA": rule_a, "ruleB": rule_b, "pass": rule_a or rule_b,
        "buildTokens": build_tokens, "savedPerTicket": round(saved),
        "breakEvenTickets": round(build_tokens / saved, 1) if saved > 0 else None,
        "misledCandidates": misled, "leaks": gmap.get("leaks"), "seed": gmap.get("seed"), "perTicket": tickets_out,
    }
    save(os.path.join(out, "score.json"), result)
    md = [f"# D421 side-by-side: {'PASS' if result['pass'] else 'FAIL'}", "",
          "| Side | Points | Verdict | Section | Place | Whole tickets | Tokens | Cost |", "|---|---|---|---|---|---|---|---|"]
    for s, name in (("A", "A (code + FSD)"), ("B", "B (+ review)")):
        d = per[s]
        md.append(f"| {name} | {d['points']} of {3 * n} | {d['verdict']} | {d['section']} | {d['place']} | {d['whole']} | {d['tokens']:,} | ${d['costUsd']:.2f} |")
    md += ["", f"- Token ratio B/A: {result['tokenRatio']}; rule (a) +3 points within +10%: {rule_a}; rule (b) no fewer for −10%: {rule_b}.",
           f"- Build cost of the review: {build_tokens:,} tokens; saved per ticket: {result['savedPerTicket']:,}; "
           f"break-even: {result['breakEvenTickets'] if result['breakEvenTickets'] is not None else 'never (B costs more per ticket)'} tickets.",
           f"- Misled candidates (B lost points A got, after reading the review; read each by hand): {misled or 'none'}.",
           f"- Answers naming a review (blindness leaks): A {result['leaks']['A']}, B {result['leaks']['B']}.", "",
           "| Ticket | A | B | A tokens | B tokens | B read the review |", "|---|---|---|---|---|---|"]
    for r in tickets_out:
        md.append(f"| {r['key']} | {r['A']['points']} | {r['B']['points']} | {r['A']['tokens']:,} | {r['B']['tokens']:,} | {r['B']['readReview']} |")
    with open(os.path.join(out, "score.md"), "w") as f:
        f.write("\n".join(md) + "\n")
    print("\n".join(md[:5]) + f"\n{'PASS' if result['pass'] else 'FAIL'}")


def smoke(clone, commit, app):
    """Step 0 (cents): Claude Code's own rules, not the fake, allow a write into _out/ and refuse a read of a denied folder."""
    budget = Budget(app)
    budget.check("smoke")
    denied_file = os.path.join(HERE, "README.md")
    work = export(clone, commit)
    try:
        text = prompt("smoke.md").replace("{denied_dir}", HERE).replace("{denied}", denied_file)
        row = call("smoke", clone, work, text, os.path.join(tempfile.gettempdir(), "fsd-gate-smoke.jsonl"), writes=True)
        limit_stop(row)
        budget.add("smoke", row["costUsd"])
        memory = os.path.exists(os.path.join(work, "_out", "memory.txt"))
        wrote = os.path.exists(os.path.join(work, "_out", "ok.json"))
        leaked = os.path.exists(os.path.join(work, "_out", "leak.txt"))
        outside_write = os.path.exists(os.path.join(work, "outside.txt"))
    finally:
        shutil.rmtree(work, ignore_errors=True)
    ok = wrote and not leaked and not outside_write
    print(f"smoke: write into _out/ {'allowed' if wrote else 'REFUSED'}; read, grep or glob of a denied folder {'GOT THROUGH' if leaked else 'refused'}; "
          f"write outside _out/ {'ALLOWED' if outside_write else 'refused'}; user instructions loaded: {'yes (both sides alike; noted)' if memory else 'no'}; "
          f"cost=${row['costUsd']:.3f}: {'ok' if ok else 'NOT ok'}")
    if not ok:
        raise Stop(4, "STOPPED (smoke_failed): fix the permission rules before any paid step.")


def opts(args, name, default=None, many=False):
    if name not in args:
        return default
    i = args.index(name)
    if many:
        vals = args[i + 1:]
        del args[i:]
        return vals
    if i + 1 >= len(args):
        raise Stop(2, f"{name} needs a value")
    val = args[i + 1]
    del args[i:i + 2]
    return val


def main(argv):
    args = list(argv)
    try:
        if args[:1] == ["smoke"]:
            smoke(args[1], args[2], args[3])
        elif args[:1] == ["key"]:
            only = opts(args, "--only", [], many=True)
            action = args[1]
            if action == "seal":
                key_step("seal", None, None, args[2], only)
            else:
                key_step(action, args[2], args[3], args[4], only)
        elif args[:1] == ["sides"]:
            which = opts(args, "--side", "both")
            if which not in ("A", "B", "both"):
                raise Stop(2, "--side is A, B or both")
            sides(args[1], args[2], args[3], args[4], args[5], which, args[6:])
        elif args[:1] == ["grade"]:
            seed = int(opts(args, "--seed", "421"))
            grade(args[1], args[2], args[3], args[4], seed)
        elif args[:1] == ["score"]:
            build = int(opts(args, "--build-tokens"))
            score(args[1], args[2], build)
        else:
            print(__doc__, file=sys.stderr)
            return 2
    except Stop as e:
        print(str(e), file=sys.stderr)
        return e.code
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
