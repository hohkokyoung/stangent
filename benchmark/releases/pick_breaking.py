#!/usr/bin/env python3
"""Phase 7b bar 5b (D630, D645): pick 10 real Sonarr commit pairs whose later commit B breaks on the target without A.

Committed, with its output and their sha256 in D645, before any paid run. Reads git only; changes nothing. Deterministic.

  pick_breaking.py --repo ~/Projects/stangent-bench/sonarr --bar1b benchmark/results/2026-12-05-release-1b > breaking.json

Two kinds, B always applying cleanly on A (the source, `dev` = A then B):
- "doesn't build": bar 1b's pairs whose truth was "doesn't build" (B on A's parent compiled and failed), taken as they are.
- "conflicts": B's patch doesn't apply on A's parent (the target, `uat`), so the release build stops on a conflict there
  and the rewrite is the fifth choice (D628 (4)). A is the nearest earlier eligible commit (at most 400 back) changing one of
  B's non-test C# files; eligibility as bar 1b's pick_pairs.py (at most 20 files and 800 lines, a C# file under src/ that
  isn't a test). B also changes at most 8 files, so one rewrite call can hold it.

No commit is in two pairs, nor in a bar 1b pair other than the three taken. "conflicts" is ranked newest B first, up to 12
candidates: the run takes the first 7 whose `dev` (A then B) builds, so 10 pairs in all.
"""
import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from pick_pairs import RANGE, BACK, git, is_test, commits, eligible, applies  # noqa: E402

CONFLICTS = 12
MAX_B_FILES = 8


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo", required=True)
    ap.add_argument("--bar1b", required=True, help="bar 1b's results folder (results.json)")
    args = ap.parse_args()
    repo = os.path.expanduser(args.repo)
    results = json.load(open(os.path.join(args.bar1b, "results.json")))
    rows = results["pairs"] if isinstance(results, dict) and "pairs" in results else results
    broke = [r for r in rows if str(r.get("truth", "")).startswith("doesn't build") or r.get("truth") == "build failed"]
    taken = [{"kind": "doesn't build", "a": r["a"], "b": r["b"], "aSubject": r.get("aSubject"), "bSubject": r.get("bSubject")} for r in broke]
    used = set()
    for r in rows:
        used.update([r["a"], r["b"]])
    all_commits = [c for c in commits(repo) if eligible(c)]
    conflicts = []
    for i in range(len(all_commits) - 1, 0, -1):
        if len(conflicts) >= CONFLICTS:
            break
        b = all_commits[i]
        if b["sha"] in used or len(b["files"]) > MAX_B_FILES:
            continue
        b_code = {f for f in b["files"] if f.endswith(".cs") and not is_test(f)}
        earlier = [c for c in reversed(all_commits[max(0, i - BACK):i]) if c["sha"] not in used]
        a = next((c for c in earlier if b_code & set(c["files"])), None)
        if a is None:
            continue
        patch = git(repo, "show", "--no-color", "--format=", "--binary", b["sha"]).stdout
        if not applies(repo, patch, a["sha"]) or applies(repo, patch, a["sha"] + "^"):
            continue
        used.update([a["sha"], b["sha"]])
        conflicts.append({
            "kind": "conflicts", "a": a["sha"], "aSubject": a["subject"], "b": b["sha"], "bSubject": b["subject"],
            "sharedFiles": sorted(b_code & set(a["files"])), "bFiles": b["files"],
        })
    json.dump({"range": RANGE, "fromBar1b": len(taken), "conflictCandidates": CONFLICTS, "pairs": taken + conflicts}, sys.stdout, indent=2)
    sys.stdout.write("\n")


if __name__ == "__main__":
    main()
