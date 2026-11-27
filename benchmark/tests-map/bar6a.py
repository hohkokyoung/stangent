#!/usr/bin/env python3
"""Phase 5 bar 6a (D523 (2), frozen 2026-11-27 before any run): the widened switch-off check against planted weak tests, no AI.

  bar6a.py <clone> <claims.json> <out-dir> --stangent <stangent.dll> [--kind change] [--max-planted 40] [--seed 5] [--jobs 4]

1. Runs `stangent tests check --kind <kind>` on the clone (the baseline verdicts for the new targets: `checked-6a-baseline.json`).
2. False rate: of the baseline pairs (checks or runs-only) whose class's test files hold a mock `Verify(` line naming the change
   line's own method (`_repo.Insert(s)` -> `.Insert(`; not a `Times.Never` one, which asserts the change doesn't happen; for a rethrow, an assert naming its caught type is not used: rethrows are
   counted in the planted half only), those `runs-only` are false; at most 5% may be.
3. Planted weak tests: for each baseline `checks` pair (seeded sample, at most --max-planted), the class's test files are
   weakened exactly as bar 2 does (bar2.weaken: every assert statement commented out; Sonarr's log asserts and teardown log
   check neutralised; strict mocks made loose), `tests check --kind <kind> --only <file>` runs, the files are put back. Caught
   when the pair is no longer `checks`; a planted copy that doesn't build or whose class fails before any switch is reported
   and not counted. Every counted planted test must be caught.
Pass: false <= 5% (with at least one keyed pair) and every counted planted test caught.
"""
import argparse, json, os, random, re, shutil, subprocess, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bar2 import weaken, class_of

CALL = re.compile(r"\.(\w+)\s*(?:<[^<>()]*>)?\s*\(")

def method_of(clone, f, line):
    try: text = open(os.path.join(clone, f)).read().split("\n")[line - 1]
    except (OSError, IndexError): return None
    m = CALL.search(text)
    return m.group(1) if m else None

def main():
    a = argparse.ArgumentParser()
    a.add_argument("clone"); a.add_argument("claims"); a.add_argument("out")
    a.add_argument("--stangent", required=True); a.add_argument("--kind", default="change")
    a.add_argument("--max-planted", type=int, default=40); a.add_argument("--seed", type=int, default=5); a.add_argument("--jobs", type=int, default=4)
    o = a.parse_args()
    clone = os.path.realpath(o.clone); os.makedirs(o.out, exist_ok=True)
    claims = json.load(open(o.claims))
    files = {}
    for t in claims["tests"]: files.setdefault(class_of(t["id"]), set()).add(t["file"])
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
    def run(only=None, jobs=o.jobs):
        cmd = ["dotnet", o.stangent, "tests", "check", "--jobs", str(jobs), "--kind", o.kind] + (["--only", only] if only else [])
        p = subprocess.run(cmd, cwd=clone, capture_output=True, text=True, timeout=36000)
        return p.stdout[-800:] + p.stderr[-800:]
    def verdicts():
        return {(v["file"], v["line"], v["class"]): v for v in json.load(open(checked))["checks"]}

    base_file = os.path.join(o.out, f"checked-6a-{o.kind}-baseline.json")
    before = os.path.join(o.out, "checked-before-6a.json")
    if os.path.exists(checked) and not os.path.exists(before): shutil.copy(checked, before)
    if not os.path.exists(base_file):
        print(run(), flush=True)
        shutil.copy(checked, base_file)
    allv = {(v["file"], v["line"], v["class"]): v for v in json.load(open(base_file))["checks"]}
    # Only the new targets: places the run under --kind decided (their verdicts are in the file with the earlier ones).
    prior = {(v["file"], v["line"], v["class"]) for v in json.load(open(before))["checks"]} if os.path.exists(before) else set()
    base = {k: v for k, v in allv.items() if k not in prior}

    keyed = []
    for (f, line, cls), v in base.items():
        if v["verdict"] not in ("checks", "runs-only"): continue
        m = method_of(clone, f, line)
        if not m: continue
        for t in sorted(with_bases(cls)):
            try: text = open(os.path.join(clone, t)).read()
            except OSError: continue
            if any("Verify(" in l and "." + m + "(" in l and "Never" not in l for l in text.split("\n")):
                keyed.append(v); break
    false = [v for v in keyed if v["verdict"] == "runs-only"]

    pool = sorted(k for k, v in base.items() if v["verdict"] == "checks")
    sample = random.Random(o.seed).sample(pool, min(o.max_planted, len(pool)))
    planted = []
    for (f, line, cls) in sample:
        saved = {}; weakened = 0
        for t in sorted(with_bases(cls)):
            path = os.path.join(clone, t)
            saved[path] = open(path).read()
            text, n = weaken(saved[path], log_helper); weakened += n
            open(path, "w").write(text)
        try:
            run(f, 1)
            v = verdicts().get((f, line, cls), {"verdict": "missing"})
        finally:
            for path, text in saved.items(): open(path, "w").write(text)
        row = {"place": f"{f}:{line}", "class": cls, "weakened": weakened, "verdict": v["verdict"], "why": v.get("why", "")}
        row["counted"] = weakened > 0 and v["verdict"] in ("checks", "runs-only")
        row["caught"] = row["counted"] and v["verdict"] == "runs-only"
        planted.append(row); print(json.dumps(row), flush=True)
    shutil.copy(base_file, checked)

    counted = [r for r in planted if r["counted"]]
    result = {
        "clone": clone, "kind": o.kind, "seed": o.seed,
        "baseline": {k: sum(1 for v in base.values() if v["verdict"] == k) for k in sorted({v["verdict"] for v in base.values()})},
        "places": len({(k[0], k[1]) for k in base}),
        "false": {"keyed": len(keyed), "runsOnly": len(false), "value": len(false) / len(keyed) if keyed else None},
        "planted": {"tried": len(planted), "counted": len(counted), "caught": sum(r["caught"] for r in counted)},
        "pass": bool(keyed) and len(false) / len(keyed) <= 0.05 and bool(counted) and all(r["caught"] for r in counted),
        "falseRows": false, "plantedRows": planted,
        "cantSwitchOff": sorted({v.get("why", "") for v in base.values() if v["verdict"] == "cant-switch-off"}),
    }
    json.dump(result, open(os.path.join(o.out, f"bar6a-{o.kind}.json"), "w"), indent=1)
    print(json.dumps({k: result[k] for k in ["baseline", "places", "false", "planted", "pass"]}))

if __name__ == "__main__":
    sys.exit(main())
