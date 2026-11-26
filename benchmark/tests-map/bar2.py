#!/usr/bin/env python3
"""Phase 5 bar 2 (D493 (2), D497 (5)): the switch-off check against planted weak tests, no AI.

  bar2.py <clone> <claims.json> <out-dir> --stangent <stangent.dll> [--max-planted 40] [--seed 5]

1. Runs `stangent tests check` on the whole clone (its verdicts are the baseline: `checked-baseline.json`).
2. False rate: of the baseline pairs whose test file has an assert naming the exit's error (`assertNamesError`), those that
   came out `runs-only` are false; at most 5% may be.
3. Planted weak tests: for each baseline `checks` pair (seeded sample, at most --max-planted), every assert statement in the
   class's test files is commented out (D503: in Sonarr also its log-count asserts, and its teardown's log check neutralised) in the checkout (an uncommitted change, which `tests check` copies into its scratch
   worktree), `tests check --only <exit file>` runs, and the file is put back. Caught when the pair is no longer `checks`
   (a planted copy that doesn't build, or whose class fails before any switch, is reported and not counted). Every planted
   weak test must be caught.
Pass: false <= 5% and every counted planted test caught.
"""
import argparse, json, os, random, re, shutil, subprocess, sys

# An assert statement: NUnit/xUnit Assert, FluentAssertions Should, a mock's Verify, Expect. Not a mock's Setup(...).Throws(...).
ASSERT = re.compile(r"\bAssert\.|\.Should\(|\bShould\.|\.Verify\(|\.VerifyAll\(|\bExpect\(")

def class_of(test_id):
    name = test_id.split("|M:", 1)[1].split("(", 1)[0]
    return name.rsplit(".", 1)[0]

def statement_end(text, i):
    depth = 0
    while i < len(text):
        ch = text[i]
        if ch == '"' and i > 0 and text[i - 1] == "@" or ch == '"' and text[max(0, i - 2):i] in ("@$", "$@"):
            # A verbatim string (`@"C:\dir\"`): no backslash escapes, `""` is a quote.
            i += 1
            while i < len(text) and not (text[i] == '"' and text[i + 1:i + 2] != '"'):
                i += 2 if text[i] == '"' else 1
        elif ch in "\"'":
            q = ch; i += 1
            while i < len(text) and text[i] != q:
                if text[i] == "\\": i += 1
                i += 1
        elif ch in "([{": depth += 1
        elif ch in ")]}":
            if depth == 0: return i
            depth -= 1
        elif ch == ";" and depth == 0: return i
        i += 1
    return -1

# D503: Sonarr's log-count asserts (`ExceptionVerification.ExpectedErrors(1)`, an Assert.Fail underneath) become "ignore the
# logs", and its test base's teardown check (no unexpected error or warning logged) is neutralised by a teardown added to each
# class, which NUnit runs before the base class's. Only where the repo has that helper (`log_helper`).
# Also its direct `AssertNoUnexpectedLogs()` and `WaitForErrors(n, ms)` calls; a strict mock (throws on any call not set up) is
# made loose. Left: `ExpectedFatals` has no ignore helper, so a planted copy logging a fatal still fails (none in seed 5's sample).
LOG_ASSERT = re.compile(r"^(\s*)ExceptionVerification\.(?:Expected(?:Errors|Warns|Fatals)\([^;]*\)|AssertNoUnexpectedLogs\(\)|WaitForErrors\([^;]*\));\s*$")
IGNORE_LOGS = "global::NzbDrone.Test.Common.ExceptionVerification.IgnoreErrors(); global::NzbDrone.Test.Common.ExceptionVerification.IgnoreWarns();"
CLASS_OPEN = re.compile(r"^(?![^\n]*\bstatic\b)[^\n/\"]*\bclass\s+\w+[^;{]*\{", re.M)
TEARDOWN = " [global::NUnit.Framework.TearDown] public void StangentWeakenedTearDown() { " + IGNORE_LOGS + " }"

def weaken(text, log_helper=False):
    """Comment out every statement that starts on a line with an assert word; returns (text, statements weakened)."""
    lines = text.split("\n"); out = []; i = 0; n = 0
    while i < len(lines):
        line = lines[i]
        stripped = line.lstrip()
        m = LOG_ASSERT.match(line) if log_helper else None
        if m:
            out.append(m.group(1) + IGNORE_LOGS + " // stangent-weakened: " + stripped); n += 1; i += 1; continue
        if ASSERT.search(line) and ".Setup(" not in line and not stripped.startswith("//") and not stripped.startswith("[") and not stripped.startswith("using "):
            # The statement may start on lines above (`Subject.Parse(x)` then `.Should()…`): back to the last line ending one.
            first = i
            while first > 0 and out and not re.search(r"[;{}]\s*$|^\s*$|^\s*//", lines[first - 1]) and not lines[first - 1].lstrip().startswith("["):
                first -= 1
            if first < i:
                del out[len(out) - (i - first):]
                i = first; line = lines[i]; stripped = line.lstrip()
            start = sum(len(l) + 1 for l in lines[:i]) + (len(line) - len(stripped))
            end = statement_end("\n".join(lines), start)
            if end < 0: out.append(line); i += 1; continue
            last = "\n".join(lines)[:end].count("\n")
            if last - i > 15: out.append(line); i += 1; continue
            for j in range(i, last + 1): out.append("// stangent-weakened: " + lines[j])
            n += 1; i = last + 1; continue
        out.append(line); i += 1
    # Every warning off in the weakened file: the repo builds warnings as errors, and a commented-out assert leaves usings,
    # variables or awaits unused (Sonarr: IDE0005), which would stop the planted copy building at all.
    body = "\n".join(out)
    if not n: return body, 0
    if log_helper: body = CLASS_OPEN.sub(lambda c: c.group(0) + TEARDOWN, body).replace("MockBehavior.Strict", "MockBehavior.Loose")
    bom = "\ufeff" if body.startswith("\ufeff") else ""
    return bom + "#pragma warning disable\n" + body[len(bom):], n

def check(stangent, clone, only):
    p = subprocess.run(["dotnet", stangent, "tests", "check", "--jobs", "1"] + (["--only", only] if only else []),
                       cwd=clone, capture_output=True, text=True, timeout=7200)
    return p.returncode, p.stdout[-800:] + p.stderr[-800:]

def verdicts(clone):
    d = json.load(open(os.path.join(clone, "specs/tests/checked.json")))
    return {(v["file"], v["line"], v["class"]): v for v in d["checks"]}

def main():
    a = argparse.ArgumentParser()
    a.add_argument("clone"); a.add_argument("claims"); a.add_argument("out")
    a.add_argument("--stangent", required=True); a.add_argument("--max-planted", type=int, default=40); a.add_argument("--seed", type=int, default=5)
    a.add_argument("--jobs", type=int, default=2)
    o = a.parse_args()
    clone = os.path.realpath(o.clone); os.makedirs(o.out, exist_ok=True)
    claims = json.load(open(o.claims))
    files = {}
    for t in claims["tests"]: files.setdefault(class_of(t["id"]), set()).add(t["file"])
    # A fixture inheriting its tests (`class F : FBase<T>`): the base class's files are weakened too.
    def with_bases(cls, seen=None):
        seen = seen or set()
        own = set(files.get(cls, set()))
        name = cls.rsplit(".", 1)[-1]
        for f in list(own) or [p for c, ps in files.items() if c.endswith("." + name) for p in ps]:
            try: text = open(os.path.join(clone, f)).read()
            except OSError: continue
            m = re.search(r"class\s+" + re.escape(name) + r"\b[^:{]*:\s*([\w.]+)", text)
            if m and m.group(1) not in seen:
                base = m.group(1).split(".")[-1]
                seen.add(m.group(1))
                for c, ps in files.items():
                    if c.rsplit(".", 1)[-1].split("`")[0] == base: own |= ps | with_bases(c, seen)
        return own
    checked = os.path.join(clone, "specs/tests/checked.json")
    log_helper = os.path.exists(os.path.join(clone, "src/NzbDrone.Test.Common/ExceptionVerification.cs"))

    base_file = os.path.join(o.out, "checked-baseline.json")
    if not os.path.exists(base_file):
        if os.path.exists(checked): os.remove(checked)
        p = subprocess.run(["dotnet", o.stangent, "tests", "check", "--jobs", str(o.jobs)], cwd=clone, capture_output=True, text=True, timeout=36000)
        print(p.stdout[-600:], flush=True)
        shutil.copy(checked, base_file)
    base = {(v["file"], v["line"], v["class"]): v for v in json.load(open(base_file))["checks"]}

    named = [v for v in base.values() if v["assertNamesError"] and v["verdict"] in ("checks", "runs-only")]
    false = [v for v in named if v["verdict"] == "runs-only"]

    pool = sorted(k for k, v in base.items() if v["verdict"] == "checks")
    sample = random.Random(o.seed).sample(pool, min(o.max_planted, len(pool)))
    planted = []
    for (f, line, cls) in sample:
        targets = sorted(with_bases(cls))
        saved = {}
        weakened = 0
        for t in targets:
            path = os.path.join(clone, t)
            saved[path] = open(path).read()
            text, n = weaken(saved[path], log_helper); weakened += n
            open(path, "w").write(text)
        try:
            code, tail = check(o.stangent, clone, f)
            v = verdicts(clone).get((f, line, cls), {"verdict": "missing"})
        finally:
            for path, text in saved.items(): open(path, "w").write(text)
        row = {"exit": f"{f}:{line}", "class": cls, "weakened": weakened, "verdict": v["verdict"], "why": v.get("why", "")}
        row["counted"] = weakened > 0 and v["verdict"] in ("checks", "runs-only")
        row["caught"] = row["counted"] and v["verdict"] == "runs-only"
        planted.append(row)
        print(json.dumps(row), flush=True)
    shutil.copy(base_file, checked)  # leave the clone with the baseline verdicts

    counted = [r for r in planted if r["counted"]]
    result = {
        "clone": clone, "seed": o.seed, "baseline": {k: sum(1 for v in base.values() if v["verdict"] == k) for k in sorted({v["verdict"] for v in base.values()})},
        "false": {"assertNamed": len(named), "runsOnly": len(false), "value": len(false) / len(named) if named else None},
        "planted": {"tried": len(planted), "counted": len(counted), "caught": sum(r["caught"] for r in counted)},
        "pass": bool(named) and len(false) / len(named) <= 0.05 and bool(counted) and all(r["caught"] for r in counted),
        "falseRows": false, "plantedRows": planted,
    }
    json.dump(result, open(os.path.join(o.out, "bar2.json"), "w"), indent=1)
    print(json.dumps({k: result[k] for k in ["baseline", "false", "planted", "pass"]}))

if __name__ == "__main__":
    sys.exit(main())
