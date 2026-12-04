#!/usr/bin/env python3
"""Bar 4's cases picked with the map only (Phase 7 grill, 2026-12-03): rescore.py, but run with the clone's
.stangent/coverage.json moved aside, so the pick has only the graph. The graph's test cases (`graphTests`) count by their
class; the share is the baseline's tests in a picked class (the pick gives none without coverage). Run as rescore.py:

  mv <clone>/.stangent/coverage.json{,.hidden}; maponly.py <clone> <history> <raw-dir> <out.json> --stangent <bin>; mv back

Each counted case's change is rebuilt in a scratch worktree of <clone> (applied forward or undone, as its plan says),
committed there, and picked with --base HEAD --head <it>. Recall and share are scored as bar4.py does.
"""
import argparse, json, os, subprocess

def run(args, cwd, inp=None, check=False):
    p = subprocess.run(args, cwd=cwd, input=inp, capture_output=True)
    if check and p.returncode != 0: raise SystemExit(f"{args} failed: {p.stderr.decode()[-500:]}")
    return p

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("clone"); ap.add_argument("history"); ap.add_argument("raw"); ap.add_argument("out")
    ap.add_argument("--stangent", required=True)
    a = ap.parse_args()
    clone, hist, raw = (os.path.abspath(os.path.expanduser(x)) for x in (a.clone, a.history, a.raw))
    plan = json.load(open(os.path.join(raw, "plan.json")))
    flags = [] if plan.get("direction") == "forward" else ["-R"]
    product = {x["commit"]: x["product"] for x in plan["commits"]}
    cases = [r for r in (json.loads(l) for l in open(os.path.join(raw, "log.jsonl")) if l.strip()) if r["status"] == "counted"]
    head = run(["git", "rev-parse", "HEAD"], clone, check=True).stdout.decode().strip()
    wt = os.path.join(raw, "_rescore")
    if not os.path.isdir(wt): run(["git", "worktree", "add", "-q", "--detach", wt, head], clone, check=True)
    out = []
    for r in cases:
        c = r["commit"]
        run(["git", "checkout", "-q", "--detach", "-f", head], wt, check=True); run(["git", "clean", "-qfd"], wt)
        patch = run(["git", "diff", "--no-renames", "--binary", f"{c}^1", c, "--"] + product[c], hist, check=True).stdout
        run(["git", "apply"] + flags + ["-"], wt, patch, check=True)
        run(["git", "-c", "user.name=bar4", "-c", "user.email=bar4@example.invalid", "commit", "-qam", f"rescore {c}"], wt, check=True)
        h = run(["git", "rev-parse", "HEAD"], wt, check=True).stdout.decode().strip()
        pick = json.loads(run([a.stangent, "tests", "pick", "--base", head, "--head", h], clone, check=True).stdout)["result"]
        level = pick["level"]
        classes = {x["class"] for x in pick["targeted"]} | ({x["class"] for x in pick["related"]} if level >= 2 else set())
        def cls(t):
            t = t.split("|", 1)[-1]; t = t[2:] if t[1:2] == ":" else t; t = t.split("(", 1)[0]
            return t.rsplit(".", 1)[0]
        classes |= {cls(t) for t in pick["graphTests"]}
        base = json.load(open(os.path.join(raw, "baseline.json")))
        pick["counts"]["share"] = 1.0 if level >= 3 else sum(1 for k in base if k.split("::")[0] in classes) / len(base)
        hit = [b for b in r["broken"] if level >= 3 or b.split("::")[0] in classes]
        out.append({"commit": c, "level": level, "rules": [x["rule"] for x in pick["rules"]], "blind": len(pick["blindSpots"]),
                    "share": pick["counts"]["share"], "broken": len(r["broken"]), "picked": len(hit),
                    "missed": sorted(set(r["broken"]) - set(hit)), "before": {"level": r["level"], "share": r["share"]}})
        print(json.dumps({k: out[-1][k] for k in ("commit", "level", "share", "picked", "broken")} | {"was": out[-1]["before"]}), flush=True)
    run(["git", "worktree", "remove", "--force", wt], clone)
    broken = sum(x["broken"] for x in out); hit = sum(x["picked"] for x in out)
    summary = {"cases": out, "counted": len(out), "brokenTests": broken, "picked": hit,
               "recall": hit / broken if broken else None,
               "meanShare": sum(x["share"] or 0 for x in out) / len(out) if out else None}
    json.dump(summary, open(a.out, "w"), indent=1)
    print(json.dumps({k: v for k, v in summary.items() if k != "cases"}))

if __name__ == "__main__":
    main()
