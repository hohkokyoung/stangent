#!/usr/bin/env python3
"""Phase 5 bar 4 (D493 (4), D519 (7)): the per-change pick against tests an undone commit really breaks. Free, no AI.

  bar4.py plan <clone> <history> <out-dir> [--window 300] [--seed 4] [--precheck] [--forward]
  bar4.py run  <clone> <history> <out-dir> --stangent <stangent> [--max-cases 12] [--max-attempts 45] [--test-filter F]
               [--dotnet-args A]   (the repo's tickets.testFilter and tickets.dotnetArgs; {root} is the scratch worktree)

<clone> holds the graph and .stangent/coverage.json at its HEAD (the base); <history> is a clone whose history reaches the
coverage commit (the clone itself for Sonarr, kavita-history for Kavita, whose testmap clone's code is that commit).

plan: the first-parent commits before the coverage commit (at most --window) that change a non-test .cs file, shuffled with
      --seed, written to plan.json with its SHA-256 (recorded before any result).
run:  in a scratch worktree of the clone at HEAD (the clone's uncommitted global.json copied in, never committed), the full
      suite runs once unchanged (the baseline). Then, in plan order, each commit's product change (test projects left out)
      is undone (`git apply -R`), committed in the worktree, built, and every test project coverage knows runs in full with
      the test filter. Broken = failed after the undo, passed in the baseline. A commit that doesn't apply, doesn't build,
      or breaks nothing is recorded and not counted. Each counted case: `stangent tests pick --base HEAD --head <undo>` in
      the clone; its picked classes (level 1: targeted; 2: and related; 3: all) against the broken tests' classes.
Pass (D493 (4)): broken tests picked / broken tests >= 0.95 over all counted cases, and the mean share of the suite <= 0.50.
"""
import argparse, glob, hashlib, json, os, random, shlex, shutil, subprocess, sys, time
import xml.etree.ElementTree as ET

def sh(args, cwd, timeout=3600, check=False):
    p = subprocess.run(args, cwd=cwd, capture_output=True, text=True, timeout=timeout)
    if check and p.returncode != 0:
        raise SystemExit(f"{' '.join(args)} failed in {cwd}:\n{p.stderr[-2000:]}")
    return p

def coverage(clone):
    return json.load(open(os.path.join(clone, ".stangent", "coverage.json")))

def test_dirs(cov):
    return sorted({os.path.dirname(c["project"]) + "/" for c in cov["classes"]})

def is_test(path, dirs):
    return any(path.startswith(d) for d in dirs)

def plan(a):
    cov = coverage(a.clone)
    dirs = test_dirs(cov)
    if a.forward:
        # D519 (7), owner 2026-11-27 ("Forward commits"): the commits made after the coverage commit, applied forward on HEAD.
        commits = sh(["git", "rev-list", "--first-parent", "--reverse", f"{cov['commit']}..HEAD"], a.history, check=True).stdout.split()[:a.window]
    else:
        commits = sh(["git", "rev-list", "--first-parent", f"--max-count={a.window + 1}", cov["commit"]], a.history, check=True).stdout.split()[1:]
    undo = [] if a.forward else ["-R"]
    picked, not_applying = [], 0
    for c in commits:
        files = sh(["git", "diff", "--name-only", "--no-renames", f"{c}^1", c], a.history).stdout.split("\n")
        product = [f for f in files if f.endswith(".cs") and not is_test(f, dirs)]
        if not product: continue
        # Fixed before any counted Kavita result (D519 (7)): only commits whose product change undoes cleanly on the clone's
        # HEAD (Kavita moved API/ into Kavita.* in March 2026 and changes fast: 2 of 35 undid cleanly), checked read-only.
        if a.precheck and subprocess.run(["git", "apply"] + undo + ["--check", "-"], cwd=a.clone, input=patch_of(a.history, c, product), capture_output=True).returncode != 0:
            not_applying += 1; continue
        picked.append({"commit": c, "product": product})
    random.Random(a.seed).shuffle(picked)
    body = {"clone": a.clone, "history": a.history, "coverageCommit": cov["commit"], "window": a.window, "seed": a.seed,
            "precheck": a.precheck, "direction": "forward" if a.forward else "undo", "notApplying": not_applying, "testDirs": dirs, "commits": picked}
    text = json.dumps(body, indent=1, sort_keys=True)
    os.makedirs(a.out, exist_ok=True)
    open(os.path.join(a.out, "plan.json"), "w").write(text)
    print(json.dumps({"plan": os.path.join(a.out, "plan.json"), "sha256": hashlib.sha256(text.encode()).hexdigest(), "commits": len(picked)}))

def patch_of(history, commit, product):
    """The commit's product change as bytes (never decoded: a text round trip can alter a patch)."""
    return subprocess.run(["git", "diff", "--no-renames", "--binary", f"{commit}^1", commit, "--"] + product, cwd=history, capture_output=True).stdout

def projects(cov):
    return sorted({c["project"] for c in cov["classes"]})

def run_suite(wt, cov, filt, results, dotnet_args=""):
    """Builds and runs every test project; returns ({test id: (class, outcome)}, error or None)."""
    shutil.rmtree(results, ignore_errors=True); os.makedirs(results)
    outcomes = {}
    extra = shlex.split(dotnet_args.replace("{root}", wt))   # the repo's tickets.dotnetArgs, as coverage built it
    for proj in projects(cov):
        b = sh(["dotnet", "build", proj, "-nologo", "-v", "q"] + extra, wt, timeout=2400)
        if b.returncode != 0:
            return None, f"build failed: {proj}: " + (b.stdout + b.stderr)[-600:]
    for i, proj in enumerate(projects(cov)):
        args = ["dotnet", "test", proj, "--no-build", "--logger", f"trx;LogFileName=r{i}.trx", "--results-directory", results] + extra
        if filt: args += ["--filter", filt]
        sh(args, wt, timeout=5400)
    for trx in glob.glob(os.path.join(results, "*.trx")):
        root = ET.parse(trx).getroot()
        ns = {"t": root.tag.split("}")[0][1:]} if root.tag.startswith("{") else {"t": ""}
        q = (lambda tag: f"t:{tag}") if ns["t"] else (lambda tag: tag)
        cls = {}
        for d in root.iter(f"{{{ns['t']}}}UnitTest" if ns["t"] else "UnitTest"):
            m = d.find(q("TestMethod"), ns)
            if m is not None: cls[d.get("id")] = m.get("className", "").split(",")[0]
        for r in root.iter(f"{{{ns['t']}}}UnitTestResult" if ns["t"] else "UnitTestResult"):
            tid = r.get("testId"); name = r.get("testName"); o = r.get("outcome")
            outcomes[f"{cls.get(tid, '')}::{name}"] = (cls.get(tid, ""), o)
    return outcomes, None

def run(a):
    p = json.load(open(os.path.join(a.out, "plan.json")))
    cov = coverage(a.clone)
    dirs = p["testDirs"]
    head = sh(["git", "rev-parse", "HEAD"], a.clone, check=True).stdout.strip()
    wt = os.path.join(a.out, "_worktree")
    if not os.path.isdir(wt):
        sh(["git", "worktree", "add", "-q", "--detach", wt, head], a.clone, check=True)
    def reset():
        sh(["git", "reset", "-q", "--hard", head], wt, check=True)
        sh(["git", "clean", "-qfd", "-e", "bin", "-e", "obj"], wt)
        for extra in ["global.json"]:
            src = os.path.join(a.clone, extra)
            if os.path.exists(src): shutil.copy(src, os.path.join(wt, extra))
    log = open(os.path.join(a.out, "log.jsonl"), "a")
    base_path = os.path.join(a.out, "baseline.json")
    if os.path.exists(base_path):
        baseline = json.load(open(base_path))
    else:
        reset(); t = time.time()
        outcomes, err = run_suite(wt, cov, a.test_filter, os.path.join(a.out, "_results"), a.dotnet_args)
        if err: raise SystemExit("baseline: " + err)
        baseline = {k: v[1] for k, v in outcomes.items()}
        json.dump(baseline, open(base_path, "w"), indent=0, sort_keys=True)
        print(f"baseline: {sum(1 for v in baseline.values() if v == 'Passed')} passed, {len(baseline)} results, {time.time() - t:.0f}s", flush=True)
    cases, attempts = [], 0
    done = {json.loads(l)["commit"]: json.loads(l) for l in open(os.path.join(a.out, "log.jsonl")) if l.strip()}
    for item in p["commits"]:
        if len([c for c in done.values() if c["status"] == "counted"]) >= a.max_cases or attempts >= a.max_attempts: break
        c = item["commit"]
        attempts += 1
        if c in done: continue
        rec = {"commit": c}
        reset()
        patch = patch_of(a.history, c, item["product"])
        undo = [] if p.get("direction") == "forward" else ["-R"]
        if subprocess.run(["git", "apply"] + undo + ["--check", "-"], cwd=wt, input=patch, capture_output=True).returncode != 0:
            rec["status"] = "does not apply"
        else:
            subprocess.run(["git", "apply"] + undo + ["-"], cwd=wt, input=patch, capture_output=True, check=True)
            sh(["git", "add", "--"] + item["product"], wt)
            sh(["git", "-c", "user.name=bar4", "-c", "user.email=bar4@example.invalid", "commit", "-q", "-m", f"{p.get('direction', 'undo')} {c}", "--"] + item["product"], wt)
            undo = sh(["git", "rev-parse", "HEAD"], wt, check=True).stdout.strip()
            t = time.time()
            outcomes, err = run_suite(wt, cov, a.test_filter, os.path.join(a.out, "_results"), a.dotnet_args)
            rec["seconds"] = round(time.time() - t)
            if err:
                rec["status"] = "does not build"; rec["error"] = err[-300:]
            else:
                broken = sorted(k for k, (cls, o) in outcomes.items() if o in ("Failed", "Error", "Timeout", "Aborted") and baseline.get(k) == "Passed")
                rec["broken"] = broken
                if not broken:
                    rec["status"] = "breaks nothing"
                else:
                    pick = json.loads(sh([a.stangent, "tests", "pick", "--base", head, "--head", undo], a.clone, timeout=900, check=True).stdout)["result"]
                    level = pick["level"]
                    classes = {x["class"] for x in pick["targeted"]} | ({x["class"] for x in pick["related"]} if level >= 2 else set())
                    hit = [b for b in broken if level >= 3 or b.split("::")[0] in classes]
                    rec.update(status="counted", level=level, rules=[r["rule"] for r in pick["rules"]], blind=len(pick["blindSpots"]),
                               share=pick["counts"]["share"], picked=len(hit), missed=sorted(set(broken) - set(hit)), summary=pick["summary"])
        done[c] = rec
        log.write(json.dumps(rec) + "\n"); log.flush()
        print(json.dumps({k: rec.get(k) for k in ("commit", "status", "level", "share", "picked", "seconds")} | {"broken": len(rec.get("broken", []))}), flush=True)
    counted = [c for c in done.values() if c["status"] == "counted"]
    broken = sum(len(c["broken"]) for c in counted); hit = sum(c["picked"] for c in counted)
    recall = hit / broken if broken else None
    share = sum(c["share"] or 0 for c in counted) / len(counted) if counted else None
    summary = {"counted": len(counted), "attempted": len(done), "skipped": {s: sum(1 for c in done.values() if c["status"] == s) for s in ("does not apply", "does not build", "breaks nothing")},
               "brokenTests": broken, "picked": hit, "recall": recall, "meanShare": share,
               "levels": {l: sum(1 for c in counted if c["level"] == l) for l in (1, 2, 3)},
               "pass": recall is not None and recall >= 0.95 and share <= 0.50}
    json.dump(summary, open(os.path.join(a.out, "summary.json"), "w"), indent=1)
    print(json.dumps(summary))

if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("mode", choices=["plan", "run"])
    ap.add_argument("clone"); ap.add_argument("history"); ap.add_argument("out")
    ap.add_argument("--window", type=int, default=300); ap.add_argument("--seed", type=int, default=4)
    ap.add_argument("--precheck", action="store_true", help="keep only commits whose undo applies cleanly on the clone's HEAD")
    ap.add_argument("--forward", action="store_true", help="the commits after the coverage commit, applied forward (not undone)")
    ap.add_argument("--stangent"); ap.add_argument("--max-cases", type=int, default=12); ap.add_argument("--max-attempts", type=int, default=45)
    ap.add_argument("--test-filter", default=""); ap.add_argument("--dotnet-args", default="")
    a = ap.parse_args()
    a.clone = os.path.abspath(os.path.expanduser(a.clone)); a.history = os.path.abspath(os.path.expanduser(a.history)); a.out = os.path.abspath(a.out)
    plan(a) if a.mode == "plan" else run(a)
