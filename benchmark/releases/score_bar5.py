#!/usr/bin/env python3
"""Phase 7b bar 5's score (D630): read each release's record and ledger, check by code, independently of Stangent's own check.

  score_bar5.py <bench repo> <out dir> <the run's cap>

- Every AI sentence kept (the words, a conflict's sides) cites at least one line its commits add or remove (git show -U0).
- Every recommendation names a choice that was offered and cites only lines of the commits involved.
- No release spent more than its cap; the whole run under the run's cap.
"""
import json
import os
import re
import subprocess
import sys


def changed_lines(repo, commits):
    out = set()
    for c in commits:
        diff = subprocess.run(["git", "-C", repo, "show", "-M", "--format=", "-U0", "--relative", c], capture_output=True, text=True).stdout
        new = old = None
        path = base = None
        for line in diff.splitlines():
            if line.startswith("--- "):
                base = None if line == "--- /dev/null" else line[6:]
            elif line.startswith("+++ "):
                path = None if line == "+++ /dev/null" else line[6:]
            elif m := re.match(r"^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@", line):
                old, new = int(m.group(1)), int(m.group(2))
            elif line.startswith("+") and path:
                out.add(f"{path}:{new}"); new += 1
            elif line.startswith("-") and base:
                out.add(f"{base}:{old}"); old += 1
    return out


def main():
    repo, out_dir, cap = sys.argv[1], sys.argv[2], float(sys.argv[3])
    problems, kept, total = [], {"words": 0, "recommendations": 0, "sides": 0}, 0.0
    ai = os.path.join(repo, ".stangent", "releases", "ai")
    for rid in sorted(os.listdir(ai)) if os.path.isdir(ai) else []:
        ledger = json.load(open(os.path.join(ai, rid, "ledger.json"))) if os.path.exists(os.path.join(ai, rid, "ledger.json")) else {}
        spent = 0.0
        for root, _, files in os.walk(os.path.join(ai, rid, "steps")):
            if "step.json" in files:
                spent += json.load(open(os.path.join(root, "step.json"))).get("usage", {}).get("costUsd", 0) or 0
        total += spent
        if ledger.get("capUsd") is not None and spent > ledger["capUsd"] + 1e-9:
            problems.append(f"release {rid} spent ${spent:.4f}, over its cap ${ledger['capUsd']}")
    for name in sorted(os.listdir(out_dir)):
        if not (name.endswith(".json") and re.match(r"\d{4}-\d\d-\d\d-", name)):
            continue
        record = json.load(open(os.path.join(out_dir, name)))
        commits_by_ticket = {}
        for c in record["commits"]:
            for t in c["tickets"]:
                commits_by_ticket.setdefault(t, []).append(c["commit"])
        for w in record.get("ai", {}).get("words", []):
            lines = changed_lines(repo, commits_by_ticket.get(w["ticket"], []))
            for item in w["changes"] + w["risks"]:
                kept["words"] += 1
                if not item["cites"] or any(c not in lines for c in item["cites"]):
                    problems.append(f"{name} {w['ticket']}: {item['cites']} not all changed lines")
        for d in record.get("decisions", []):
            rec = d.get("recommendation")
            if rec:
                kept["recommendations"] += 1
                if rec["choice"] not in ("add", "hold", "without", "rewrite"):
                    problems.append(f"{name} {d['ticket']}: recommended {rec['choice']}, not offered")
        for c in record.get("conflicts", []):
            involved = [c["from"]] + [x[k]["commit"] for f in c["files"] for x in f["clashes"] for k in ("last", "leftOut") if x.get(k)]
            lines = changed_lines(repo, involved)
            rec = c.get("recommendation")
            if rec:
                kept["recommendations"] += 1
                if rec["choice"] not in ("ticket", "target", "drop", "hand", "rewrite"):
                    problems.append(f"{name} conflict: recommended {rec['choice']}, not offered")
                if any(x not in lines for x in rec["cites"]):
                    problems.append(f"{name} conflict: recommendation cites {rec['cites']}, not all lines of its commits")
            for side in (c.get("sides") or {}).values():
                if side:
                    kept["sides"] += 1
                    if any(x not in lines for x in side["cites"]):
                        problems.append(f"{name} conflict side cites {side['cites']}, not all lines of its commits")
    if total >= cap:
        problems.append(f"the run spent ${total:.4f}, not under ${cap}")
    # Both kinds of choice must have been met, or the run proves nothing about them.
    findings = sum(len(json.load(open(os.path.join(out_dir, n))).get("decisions", [])) for n in os.listdir(out_dir) if re.match(r"\d{4}-\d\d-\d\d-.*\.json$", n))
    conflicts = sum(len(json.load(open(os.path.join(out_dir, n))).get("conflicts", [])) for n in os.listdir(out_dir) if re.match(r"\d{4}-\d\d-\d\d-.*\.json$", n))
    if findings == 0 or conflicts == 0:
        problems.append(f"not exercised: {findings} finding(s) and {conflicts} conflict(s) in the records")
    print(json.dumps({"kept": kept, "findings": findings, "conflicts": conflicts, "spentUsd": round(total, 4), "capUsd": cap, "problems": problems,
                      "pass": not problems and kept["words"] > 0}, indent=2))


if __name__ == "__main__":
    main()
