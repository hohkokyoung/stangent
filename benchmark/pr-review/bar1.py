#!/usr/bin/env python3
"""Phase 6 bar 1 (D544, benchmark/pr-review/README.md): planted test-expectation changes (a) and real commits (b, c).

  bar1.py plant <clone> --base <sha> --stangent <cmd> --out <dir> [--seed 6] [--per-kind 5]
  bar1.py real  <clone> --base <sha> --stangent <cmd> --out <dir> [--seed 6] [--count 10] [--window 600] [--history <full clone>]

Each change is committed in a scratch git worktree on top of the base and reviewed from the clone; the worktree is removed.
Plants are made by code from the test files' text, not from the graph the review reads.
"""
import argparse, json, os, random, re, shlex, shutil, subprocess, sys, tempfile

TEST_PATH = re.compile(r"(?i)(^|/)(tests?|[\w.]*\.Tests?)/|(Tests?|Fixture)\.cs$")
ATTR = re.compile(r"^\s*\[(Test|TestCase|Fact|Theory|InlineData|TestCaseSource|Ignore|Explicit|Category|Description|Retry|Timeout|Order|NonParallelizable|Values|Platform)\b")
TEST_ATTR = re.compile(r"^\s*\[(Test|TestCase|Fact|Theory)\b")
SIG = re.compile(r"^\s*(public|internal|private|protected)?\s*(async\s+)?(void|Task)\s+(\w+)\s*\(")
ASSERT = re.compile(r"(?<![\w$])(?:Assert\w*\s*[.(<]|Should\w*\s*[(<]|Verify(?!able)\w*\s*[(<]|Expect\w*\s*[(<])")
NUM = re.compile(r"(?<![\w.])(\d+)(\.\d+)?([mMdDfFlL]?)\b")
ROW = re.compile(r"^\s*\[\s*(TestCase|InlineData)\s*\(")
ASSIGN = re.compile(r"^\s*var\s+(\w+)\s*=\s*-?\d+(\.\d+)?[mMdDfFlL]?\s*;\s*$")


def git(cwd, *args, check=True, input=None):
    r = subprocess.run(["git", *args], cwd=cwd, capture_output=True, text=True, input=input)
    if check and r.returncode != 0:
        raise RuntimeError(f"git {' '.join(args)}: {r.stderr.strip()}")
    return r.stdout


def tests_in(lines):
    """Test methods by text: (first attribute line, signature line, body end line), 0-based."""
    found = []
    i = 0
    while i < len(lines):
        if TEST_ATTR.match(lines[i]):
            start = i
            while start > 0 and ATTR.match(lines[start - 1]):
                start -= 1
            j = i
            while j < len(lines) and not SIG.match(lines[j]):
                if not ATTR.match(lines[j]) and lines[j].strip() and not lines[j].strip().startswith("//"):
                    break
                j += 1
            if j < len(lines) and SIG.match(lines[j]):
                depth, k, opened = 0, j, False
                while k < len(lines):
                    code = re.sub(r'"(\\.|[^"\\])*"', '""', lines[k])
                    depth += code.count("{") - code.count("}")
                    opened = opened or "{" in code
                    if opened and depth <= 0:
                        break
                    if "=>" in code and not opened and code.rstrip().endswith(";"):
                        break
                    k += 1
                found.append((start, j, k))
                i = k + 1
                continue
        i += 1
    return found


def candidates(clone, base):
    files = [f for f in git(clone, "ls-tree", "-r", "--name-only", base).splitlines() if f.endswith(".cs") and TEST_PATH.search(f)]
    out = {k: [] for k in ["assert-changed", "data-row-changed", "expected-changed", "assert-deleted", "test-deleted", "skipped"]}
    for f in files:
        try:
            text = git(clone, "show", f"{base}:{f}")
        except RuntimeError:
            continue
        lines = text.split("\n")
        for (start, sig, end) in tests_in(lines):
            name = SIG.match(lines[sig]).group(4)
            body = range(sig + 1, end + 1)
            asserts = [i for i in body if ASSERT.search(lines[i]) and not lines[i].strip().startswith("//")]
            for i in asserts:
                if NUM.search(lines[i]):
                    out["assert-changed"].append({"file": f, "line": i, "test": name})
                out["assert-deleted"].append({"file": f, "line": i, "test": name})
            for i in range(start, sig):
                if ROW.match(lines[i]) and NUM.search(lines[i]):
                    out["data-row-changed"].append({"file": f, "line": i, "test": name})
            for i in body:
                m = ASSIGN.match(lines[i])
                if m and any(re.search(rf"(?<![\w$]){re.escape(m.group(1))}(?![\w$])", lines[a]) for a in asserts if a != i):
                    out["expected-changed"].append({"file": f, "line": i, "test": name})
            out["test-deleted"].append({"file": f, "line": start, "end": end, "test": name})
            if not any(re.search(r"\[\s*(Ignore|Explicit)\b|Skip\s*=", lines[a]) for a in range(start, sig + 1)):
                out["skipped"].append({"file": f, "line": start, "test": name})
    return out


def bump(line, last=False):
    ms = list(NUM.finditer(line))
    if not ms:
        return None
    m = ms[-1] if last else ms[0]
    n = str(int(m.group(1)) + 1)
    return line[:m.start(1)] + n + line[m.end(1):]


def plant(lines, p, kind):
    """Edits lines; returns the new-side 1-based line range a flag should land in."""
    i = p["line"]
    if kind in ("assert-changed", "expected-changed"):
        lines[i] = bump(lines[i]); return (i + 1, i + 1)
    if kind == "data-row-changed":
        lines[i] = bump(lines[i], last=True); return (i + 1, i + 1)
    if kind == "assert-deleted":
        del lines[i]; return (max(1, i), i + 1)
    if kind == "test-deleted":
        del lines[i:p["end"] + 1]; return (max(1, i), i + 1)
    if kind == "skipped":
        indent = re.match(r"^\s*", lines[i]).group(0)
        lines.insert(i, f'{indent}[Ignore("planted")]'); return (i + 1, i + 1)
    raise ValueError(kind)


def review(clone, stangent, base, head):
    cmd = shlex.split(stangent) + ["pr", "review", "--base", base, "--head", head]
    r = subprocess.run(cmd, cwd=clone, capture_output=True, text=True)
    try:
        env = json.loads(r.stdout)
    except json.JSONDecodeError:
        raise RuntimeError(f"pr review gave no JSON: {r.stdout[:300]} {r.stderr[:300]}")
    if not env.get("ok"):
        raise RuntimeError(f"pr review failed: {json.dumps(env)[:500]}")
    return env["result"]


class Scratch:
    def __init__(self, clone, base):
        self.clone, self.base = clone, base
        self.dir = tempfile.mkdtemp(prefix="bar1-")
        shutil.rmtree(self.dir)
        git(clone, "worktree", "add", "--detach", "-q", self.dir, base)

    def commit(self, message):
        git(self.dir, "add", "-A")
        git(self.dir, "-c", "user.name=bar1", "-c", "user.email=bar1@example.com", "commit", "-q", "--no-verify", "-m", message)
        return git(self.dir, "rev-parse", "HEAD").strip()

    def reset(self):
        git(self.dir, "reset", "-q", "--hard", self.base)

    def close(self):
        git(self.clone, "worktree", "remove", "--force", self.dir, check=False)


def cmd_plant(a):
    rng = random.Random(a.seed)
    cands = candidates(a.clone, a.base)
    plan = []
    for kind, items in cands.items():
        items = sorted(items, key=lambda x: (x["file"], x["line"]))
        rng.shuffle(items)
        seen = set()
        for p in items:
            if len([x for x in plan if x["kind"] == kind]) >= a.per_kind:
                break
            if (p["file"], p["test"]) in seen:
                continue
            seen.add((p["file"], p["test"]))
            plan.append(dict(p, kind=kind))
    os.makedirs(a.out, exist_ok=True)
    json.dump({"base": a.base, "seed": a.seed, "available": {k: len(v) for k, v in cands.items()}, "plants": plan}, open(os.path.join(a.out, "plants.json"), "w"), indent=1)
    s = Scratch(a.clone, a.base)
    results = []
    try:
        for n, p in enumerate(plan, 1):
            s.reset()
            path = os.path.join(s.dir, p["file"])
            text = open(path, encoding="utf-8-sig").read()
            crlf = "\r\n" in text
            lines = text.replace("\r\n", "\n").split("\n")
            lo, hi = plant(lines, p, p["kind"])
            out = "\n".join(lines)
            open(path, "w", encoding="utf-8", newline="").write(out.replace("\n", "\r\n") if crlf else out)
            head = s.commit(f"plant {n} {p['kind']}")
            r = review(a.clone, a.stangent, a.base, head)
            flags = r["testChanges"]
            def line_of(at): return int(at.rsplit(":", 1)[1])
            caught = [f for f in flags if f["kind"] == p["kind"] and f["file"] == p["file"] and lo - 1 <= line_of(f["at"]) <= hi + (1 if p["kind"] in ("assert-deleted", "test-deleted") else 0)]
            results.append(dict(p, caught=bool(caught), expect=[lo, hi], flags=flags))
            print(f"{n:2} {p['kind']:17} {'caught' if caught else 'MISSED'}  {p['file']}:{p['line'] + 1}  ({len(flags)} flag(s))", flush=True)
    finally:
        s.close()
    got = sum(1 for x in results if x["caught"])
    summary = {"plants": len(results), "caught": got, "byKind": {k: [sum(1 for x in results if x["kind"] == k and x["caught"]), sum(1 for x in results if x["kind"] == k)] for k in cands},
               "otherFlags": sum(len([f for f in x["flags"] if f["kind"] != x["kind"]]) for x in results), "pass": got == len(results)}
    json.dump({"summary": summary, "results": results}, open(os.path.join(a.out, "plant-results.json"), "w"), indent=1)
    print(json.dumps(summary))


def cmd_real(a):
    rng = random.Random(a.seed)
    hist = a.history or a.clone   # a clone without history before its base reads it from a full clone (as bar 4, D519 (7))
    if a.forward:   # D547: the commits made after the base, applied forward (Kavita, as bar 4's D519 (7))
        revs = git(hist, "rev-list", "--first-parent", "--reverse", f"{a.base}..HEAD").split()
    else:
        revs = git(hist, "rev-list", "--first-parent", f"--max-count={a.window}", f"{a.base}~1").split()
    picked = []
    for c in revs:
        st = git(hist, "diff", "--name-status", "--no-renames", f"{c}~1", c, check=False)
        mods = [l.split("\t", 1)[1] for l in st.splitlines() if l.startswith("M\t") and l.endswith(".cs") and TEST_PATH.search(l.split("\t", 1)[1])]
        if mods:
            picked.append(c)
    picked.sort()
    rng.shuffle(picked)
    s = Scratch(a.clone, a.base)
    kept, skipped = [], []
    os.makedirs(a.out, exist_ok=True)
    try:
        for c in picked:
            if len(kept) >= a.count + a.skip_kept:
                break
            s.reset()
            try:
                patch = git(hist, "diff", "--no-renames", "--binary", *((f"{c}~1", c) if a.forward else (c, f"{c}~1")))
            except RuntimeError:
                skipped.append({"commit": c, "why": "its files aren't in the history clone (a partial clone; nothing fetched)"})
                continue
            r = subprocess.run(["git", "apply", "--index", "-"], cwd=s.dir, input=patch, capture_output=True, text=True)
            if r.returncode != 0:
                skipped.append({"commit": c, "why": "doesn't undo cleanly on the base"})
                continue
            head = s.commit(f"{'apply' if a.forward else 'undo'} {c[:10]}")
            res = review(a.clone, a.stangent, a.base, head)
            subject = git(hist, "log", "-1", "--format=%s", c).strip()
            diff = git(a.clone, "diff", "--no-renames", "-U3", a.base, head)
            open(os.path.join(a.out, f"{'apply' if a.forward else 'undo'}-{c[:10]}.diff"), "w").write(diff)
            kept.append({"commit": c, "subject": subject, "head": head, "flags": res["testChanges"], "warnings": res["tests"]["warnings"],
                         "dependents": res["impact"]["dependents"], "rulings": res["impact"]["rulings"]["items"], "touches": res["touches"],
                         "summary": res["summary"]})
            print(f"{len(kept):2} {c[:10]} {len(res['testChanges'])} flag(s), {len(res['tests']['warnings'])} ⚠, {len(res['impact']['dependents'])} dependent(s)  {subject[:60]}", flush=True)
    finally:
        s.close()
    kept = kept[a.skip_kept:]
    name = "real-results.json" if not a.skip_kept and not a.forward else ("real-forward-results.json" if a.forward else f"real-results-after-{a.skip_kept}.json")
    json.dump({"base": a.base, "seed": a.seed, "forward": a.forward, "candidates": len(picked), "kept": kept, "skipped": skipped}, open(os.path.join(a.out, name), "w"), indent=1)
    print(json.dumps({"kept": len(kept), "skipped": len(skipped), "flags": sum(len(k["flags"]) for k in kept),
                      "warnings": sum(len(k["warnings"]) for k in kept), "dependents": sum(len(k["dependents"]) for k in kept)}))


def main():
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    for name in ("plant", "real"):
        p = sub.add_parser(name)
        p.add_argument("clone")
        p.add_argument("--base", required=True)
        p.add_argument("--stangent", required=True)
        p.add_argument("--out", required=True)
        p.add_argument("--seed", type=int, default=6)
        p.add_argument("--per-kind", type=int, default=5)
        p.add_argument("--count", type=int, default=10)
        p.add_argument("--window", type=int, default=600)
        p.add_argument("--forward", action="store_true", help="apply the commits after the base forward instead of undoing earlier ones (D547)")
        p.add_argument("--skip-kept", type=int, default=0, help="leave out the first N commits that apply (they were counted in an earlier run, D547)")
        p.add_argument("--history", help="a full clone holding the commits before the base, when the clone lacks them")
    a = ap.parse_args()
    {"plant": cmd_plant, "real": cmd_real}[a.cmd](a)


if __name__ == "__main__":
    main()
