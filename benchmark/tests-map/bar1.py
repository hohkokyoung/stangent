#!/usr/bin/env python3
"""Phase 5 bar 1 (D493 (1)): layer 1's "tested by" against real coverage runs, no AI.

  bar1.py <clone> <claims.json> <out-dir> [--pairs 150] [--tests 40] [--seed 5] [--grain method|class] [--extra-filter F]

--grain class (D495 (4), the fix attempt): claims are test classes from `stangent tests coverage`. Precision: each sampled
(exit, class) pair, the class re-run alone with coverage, runs the exit's line. Recall: each sampled test case run alone;
every measured exit whose line it ran lists the test's class. Only exits the claims mark measured count.

claims.json comes from `dotnet run --project benchmark/Stangent.Benchmark -- --tested-by-claims <clone> --out <file>`.

Precision: a seeded sample of (exit, test) pairs the graph claims; each test is run alone with line coverage, and the pair is
right when the exit's own line was executed. Recall: a seeded sample of test cases, each run alone with coverage; every exit
place whose line it executed should list it. Tests in projects that can't run here (Windows- or Mono-only, or needing a live
app: Integration, Automation) are left out of both samples, before sampling. A test that doesn't run (no match, build or
start error) is reported and left out of the counts. Pass: precision >= 0.95 and recall >= 0.80.
"""
import argparse, json, os, random, re, subprocess, sys, glob, shutil, time
import xml.etree.ElementTree as ET

SKIP = re.compile(r"Windows|Mono|Integration|Automation", re.I)

def fqn(test_id):
    if "|M:" not in test_id: return test_id + "."  # a class: every test in it
    m = test_id.split("|M:", 1)[1]
    return m.split("(", 1)[0]

def class_of(test_id):
    name = fqn(test_id)
    return name.rsplit(".", 1)[0]

EXTRA = ""
PROPS = []  # --build-args: the product's build properties, for the build and every --no-build run (fresh check)
SETTINGS = ["--", "DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.ExcludeByFile=**/Migrations/*.cs",
            "DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Exclude=[*.Tests]*,[*.Test]*,[*.Test.Common]*"]

def proj_path(clone, project):
    return os.path.join(clone, project.split("project:", 1)[1])

def resolve(fn, sources, clone, known):
    """A cobertura file name to a repo path: through its <source> roots, else by the claims' files it ends with."""
    for s in sources:
        full = os.path.join(s, fn)
        if os.path.isabs(full) and os.path.exists(full):
            return os.path.relpath(os.path.realpath(full), os.path.realpath(clone)).replace(os.sep, "/")
    fn = fn.replace(os.sep, "/")
    hits = [k for k in known if k == fn or k.endswith("/" + fn)]
    return hits[0] if len(hits) == 1 else fn

def run_one(clone, test, work, i, known):
    proj = proj_path(clone, test["project"])
    name = fqn(test["id"])
    res_dir = os.path.join(work, f"run{i}")
    shutil.rmtree(res_dir, ignore_errors=True)
    # "Contains": NUnit's adapter runs out of memory on an escaped "(" in a filter; a test whose name is a prefix of another's
    # runs that one too (rare), which can only add lines.
    filt = f"FullyQualifiedName~{name}"
    if EXTRA: filt = f"({filt})&({EXTRA})"
    cmd = ["dotnet", "test", proj] + PROPS + ["--no-build", "--filter", filt, "--collect", "XPlat Code Coverage", "--results-directory", res_dir,
           "--logger", "console;verbosity=minimal"] + SETTINGS
    t0 = time.time()
    p = subprocess.run(cmd, cwd=clone, capture_output=True, text=True, timeout=600)
    out = p.stdout + p.stderr
    # Ran = passed + failed: a skipped or ignored test reports in the total but runs nothing (fresh check).
    passed = re.search(r"Passed:\s+(\d+)", out); failed_n = re.search(r"Failed:\s+(\d+)", out)
    ran = (int(passed.group(1)) if passed else 0) + (int(failed_n.group(1)) if failed_n else 0)
    covered = {}
    lines_known = {}
    for xml in glob.glob(os.path.join(res_dir, "**", "coverage.cobertura.xml"), recursive=True):
        root = ET.parse(xml).getroot()
        sources = [s.text or "" for s in root.iter("source")]
        for cls in root.iter("class"):
            fn = cls.get("filename") or ""
            rel = resolve(fn, sources, clone, known)
            if rel not in known: continue
            all_lines = {int(ln.get("number")) for ln in cls.iter("line")}
            lines_known.setdefault(rel, set()).update(all_lines)
            hit = {int(ln.get("number")) for ln in cls.iter("line") if int(ln.get("hits", "0")) > 0}
            if hit: covered.setdefault(rel, set()).update(hit)
    failed = bool(failed_n and int(failed_n.group(1)) > 0)
    return {"test": test["id"], "ran": ran, "failed": failed, "seconds": round(time.time() - t0, 1),
            "covered": covered, "lines": lines_known, "exit": p.returncode, "tail": out[-600:] if ran == 0 else ""}

def main():
    a = argparse.ArgumentParser()
    a.add_argument("clone"); a.add_argument("claims"); a.add_argument("out")
    a.add_argument("--pairs", type=int, default=150); a.add_argument("--tests", type=int, default=40); a.add_argument("--seed", type=int, default=5)
    a.add_argument("--grain", default="method", choices=["method", "class"]); a.add_argument("--extra-filter", default="")
    a.add_argument("--build-args", default="")
    o = a.parse_args()
    global EXTRA, PROPS; EXTRA = o.extra_filter; PROPS = o.build_args.split()
    clone = os.path.realpath(o.clone)
    d = json.load(open(o.claims))
    cases = {t["id"]: t for t in d["tests"] if not SKIP.search(t["project"] or "")}
    if o.grain == "class":
        claimers = {c["id"]: c for c in d["classes"] if not SKIP.search(c["project"] or "")}
        exits = [e for e in d["exits"] if e.get("measured")]
    else:
        claimers = cases
        exits = d["exits"]
    tests = {**cases, **claimers}
    def claimed(e, t): return (class_of(t) if o.grain == "class" else t) in e["tests"]
    known = sorted({e["file"] for e in exits})
    pairs = [(i, t) for i, e in enumerate(exits) for t in e["tests"] if t in claimers]
    rng = random.Random(o.seed)
    pair_sample = rng.sample(pairs, min(o.pairs, len(pairs)))
    test_sample = rng.sample(sorted(cases), min(o.tests, len(cases)))
    os.makedirs(o.out, exist_ok=True)
    work = os.path.join(o.out, "work"); os.makedirs(work, exist_ok=True)

    for proj in sorted({tests[t]["project"] for _, t in pair_sample} | {tests[t]["project"] for t in test_sample}):
        b = subprocess.run(["dotnet", "build", proj_path(clone, proj), "-v", "q", "-nologo"] + PROPS, cwd=clone, capture_output=True, text=True)
        print("build", proj, "ok" if b.returncode == 0 else "FAILED", flush=True)

    runs = {}
    cache = os.path.join(o.out, "runs.jsonl")
    if os.path.exists(cache):
        for line in open(cache):
            r = json.loads(line); r["covered"] = {k: set(v) for k, v in r["covered"].items()}
            r["lines"] = {k: set(v) for k, v in r["lines"].items()}; runs[r["test"]] = r
    need = [t for t in dict.fromkeys([t for _, t in pair_sample] + test_sample) if t not in runs]
    with open(cache, "a") as fh:
        for n, t in enumerate(need):
            r = run_one(clone, tests[t], work, len(runs), known)
            runs[t] = r
            fh.write(json.dumps({**r, "covered": {k: sorted(v) for k, v in r["covered"].items()}, "lines": {k: sorted(v) for k, v in r["lines"].items()}}) + "\n"); fh.flush()
            print(f"[{n + 1}/{len(need)}] ran={r['ran']} {r['seconds']}s {fqn(t)}", flush=True)
            shutil.rmtree(os.path.join(work, f"run{len(runs) - 1}"), ignore_errors=True)

    def executed(r, e): return e["line"] in r["covered"].get(e["file"], set())
    def measurable(r, e): return e["line"] in r["lines"].get(e["file"], set())
    right = wrong = skipped = unmeasurable = 0; wrong_rows = []
    for i, t in pair_sample:
        r = runs[t]
        if r["ran"] == 0: skipped += 1; continue
        # An exit line with no coverage point (a throw inside a longer expression) can't be seen run: left out, counted.
        if not measurable(r, exits[i]): unmeasurable += 1; continue
        if executed(r, exits[i]): right += 1
        else: wrong += 1; wrong_rows.append({"test": t, "exit": f"{exits[i]['file']}:{exits[i]['line']}", "what": exits[i]["what"]})
    found = missed = tskipped = 0; missed_rows = []
    for t in test_sample:
        r = runs[t]
        if r["ran"] == 0: tskipped += 1; continue
        for e in exits:
            if executed(r, e):
                if claimed(e, t): found += 1
                else: missed += 1; missed_rows.append({"test": t, "exit": f"{e['file']}:{e['line']}", "what": e["what"]})
    prec = right / (right + wrong) if right + wrong else None
    rec = found / (found + missed) if found + missed else None
    result = {
        "clone": clone, "commit": d["commit"], "seed": o.seed, "grain": o.grain, "exitsMeasured": len(exits), "pairsClaimed": len(pairs), "testsInScope": len(tests),
        "precision": {"right": right, "wrong": wrong, "notRun": skipped, "unmeasurable": unmeasurable, "value": prec},
        "failedTests": sum(1 for r in runs.values() if r.get("failed")),
        "recall": {"found": found, "missed": missed, "testsNotRun": tskipped, "value": rec},
        "pass": prec is not None and rec is not None and prec >= 0.95 and rec >= 0.80,
        "wrong": wrong_rows, "missed": missed_rows,
    }
    json.dump(result, open(os.path.join(o.out, "bar1.json"), "w"), indent=1)
    print(json.dumps({k: result[k] for k in ["precision", "recall", "pass"]}))

if __name__ == "__main__":
    sys.exit(main())
