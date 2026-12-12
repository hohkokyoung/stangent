#!/usr/bin/env python3
"""D426 (5)'s score (benchmark/features/plan.md, "Scoring" and "The bars, frozen before it runs").

usage: score.py <out> [--no-keyrun]

For every candidate setup.sh kept (precheck.json), and each arm run.sh recorded under <out>/<id>/<A|B>/:
- green: the arm stopped `fixed` (its approved tests pass, checks 1-5 pass);
- right by the key: the sealed key (sealed/<id>.patch) applied on the arm's branch (bench/<arm>-<KEY> in the sealed
  checkout), the key's files first put back as the sealed commit has them, and the key's fixtures run whole: every
  test passes (keyrun.py, on a throwaway clone outside this repo, removed after). Saved as <out>/<id>/<arm>/key-run.json
  and not run again; --no-keyrun scores only what's saved;
- wrong tests: green but not right by the key;
- tokens and cost: the fixer calls' (agent-run.json's `fixer` steps), as D345 counted them. The test writer and the
  stand-in are shared by both arms and reported apart.

The bars, frozen 2026-11-20 before anything ran:
1. D426 works: arm A right by the key on at least 6 of the 10 features. A feature that never reached arm A (tests
   refused, not approved) counts as not right.
2. Slicing stays: arm A right by the key on more features than arm B, or on as many for fewer tokens (over the features
   both arms ran). Otherwise the slicer's default becomes one slice per feature (D343).
3. Reported, no bar: wrong tests per arm; the levels the writer chose; tests the stand-in changed.

D471: a feature whose tests were written from simulated answers (answerer.sh: the answerer saw the developers' commit)
is biased toward the key. It is marked "answers: simulated (biased)", left out of "right by the key" and the bars, and
counted apart as "right with simulated answers (biased)", which feeds no bar.

D479: an arm whose key fails only to compile (the developers' tests call names Stangent chose differently) is run again
with the key's names adapted: a Sonnet call with no tools (prompts/key-adapter.md) sees the compile errors, Stangent's
code change and the key's files, all in the private logs folder; keyrun.py writes its files only when code's check
passes (literals, test attributes and the count of assertions exactly the key's). Saved as key-run-adapted.json, counted
apart as "right with names adapted", no bar. FEATURES_ADAPT=0 turns it off; it spends from STANGENT_COST_DIR's ledger
and stops at STANGENT_MAX_COST.

Writes <out>/score.json and <out>/score.md, and prints the markdown. Counts only: no test name leaves the key run.
Standard library only.
"""
import json
import os
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.environ.get("FEATURES_ROOT", os.path.expanduser("~/Projects/stangent-bench/features"))
LOGS = os.environ.get("FEATURES_LOGS", os.path.expanduser("~/Projects/stangent-bench/features-logs"))
ARMS = ("A", "B")
BAR_RIGHT = 6
BAR_OF = 10


def load(path, default=None):
    try:
        with open(path) as f:
            return json.load(f)
    except (OSError, ValueError):
        return default


def key_run(out, fid, app, key, arm, manifest):
    """The key on the arm's branch, once; its saved result after that."""
    saved = os.path.join(out, fid, arm, "key-run.json")
    if os.path.exists(saved):
        return load(saved)
    checkout = os.path.join(ROOT, fid)
    branch = "bench/%s-%s" % (arm, key)
    if subprocess.run(["git", "-C", checkout, "rev-parse", "-q", "--verify", "refs/heads/" + branch],
                      capture_output=True).returncode != 0:
        res = {"result": "no-branch"}
        with open(saved, "w") as f:
            json.dump(res, f, indent=1)
        return res
    work = os.path.join(LOGS, fid, "score-" + arm)
    shutil.rmtree(work, ignore_errors=True)
    os.makedirs(os.path.dirname(work), exist_ok=True)
    try:
        subprocess.run(["git", "clone", "-q", "-b", branch, checkout, work], check=True)
        # No remote, as in the sealed checkout: Sonarr's SourceLink refuses a file:// origin as a host.
        subprocess.run(["git", "-C", work, "remote", "remove", "origin"], check=True)
        log_json = os.path.join(LOGS, fid, "score-%s-key.json" % arm)
        subprocess.run([sys.executable, "-I", os.path.join(HERE, "keyrun.py"), "run", work, app, log_json,
                        "--patch", os.path.join(HERE, "sealed", fid + ".patch"),
                        "--base-files", manifest[fid]["sealedCommit"]], check=True, stdout=subprocess.DEVNULL)
        res = load(log_json, {"result": "none"})
    finally:
        # The clone holds the key, built: never left beside the checkouts.
        shutil.rmtree(work, ignore_errors=True)
    with open(saved, "w") as f:
        json.dump(res, f, indent=1, sort_keys=True)
        f.write("\n")
    return res


ADAPT_USD = 1.0


def spend_ok(usd):
    """The run's shared cost ledger (plugin/scripts/cost-guard.sh's `spent`): room for one more call of <usd>?"""
    led, cap = os.environ.get("STANGENT_COST_DIR"), os.environ.get("STANGENT_MAX_COST")
    if not led or not cap or cap == "none":
        return True
    try:
        spent = sum(float(x) for x in open(os.path.join(led, "spent")).read().split())
    except (OSError, ValueError):
        spent = 0.0
    return spent + usd <= float(cap)


def record_spend(usd):
    led = os.environ.get("STANGENT_COST_DIR")
    if led and usd:
        with open(os.path.join(led, "spent"), "a") as f:
            f.write("%s\n" % usd)


def key_adapted(out, fid, app, key, arm, manifest):
    """D479: the key with its names adapted to the arm's, once; its saved result after that."""
    saved = os.path.join(out, fid, arm, "key-run-adapted.json")
    if os.path.exists(saved):
        return load(saved)
    if os.environ.get("FEATURES_ADAPT", "1") == "0":
        return None
    if not spend_ok(ADAPT_USD):
        return {"result": "not-run", "why": "the run's cost cap"}
    checkout = os.path.join(ROOT, fid)
    branch = "bench/%s-%s" % (arm, key)
    base = manifest[fid]["sealedCommit"]
    patch = os.path.join(HERE, "sealed", fid + ".patch")
    private = os.path.join(LOGS, fid, "adapt-" + arm)
    shutil.rmtree(private, ignore_errors=True)
    os.makedirs(private)
    cost = 0.0
    res = {"result": "none"}
    try:
        for attempt in (1, 2):
            work = os.path.join(private, "work")
            shutil.rmtree(work, ignore_errors=True)
            subprocess.run(["git", "clone", "-q", "-b", branch, checkout, work], check=True)
            subprocess.run(["git", "-C", work, "remote", "remove", "origin"], check=True)
            inp = os.path.join(private, "input-%d.md" % attempt)
            # The second try after a compile error starts from the first answer's files, with the errors they still have.
            again = attempt == 2 and res.get("result") == "compile-error"
            subprocess.run([sys.executable, "-I", os.path.join(HERE, "keyrun.py"), "adapt-input", work, app, inp, "--patch", patch,
                            "--base-files", base, "--prompt", os.path.join(HERE, "prompts", "key-adapter.md")]
                           + (["--adapted", os.path.join(private, "answer-1.json")] if again else []), check=True, stdout=subprocess.DEVNULL)
            if attempt == 2:
                with open(inp, "a") as f:
                    f.write("\n# Your previous answer\n\n%s\n" % (
                        "It still doesn't compile: the errors above are what's left, and the files above are as you left them. "
                        "Answer again with every file changed from the developers' (whole). If what's left needs behaviour Stangent "
                        "didn't build, not a name, leave it." if again else "Code refused it: %s" % "; ".join(res.get("refused") or [])))
            raw = os.path.join(private, "result-%d.json" % attempt)
            with open(inp) as stdin, open(raw, "w") as stdout:
                subprocess.run([os.environ.get("CLAUDE", "claude"), "-p", "--model", "claude-sonnet-5-5", "--effort", "medium", "--tools", "",
                                "--setting-sources", "", "--settings", '{"autoMemoryEnabled":false}', "--strict-mcp-config",
                                "--disable-slash-commands", "--no-session-persistence", "--max-turns", "3", "--max-budget-usd", str(ADAPT_USD),
                                "--json-schema", open(os.path.join(HERE, "prompts", "key-adapter.schema.json")).read(), "--output-format", "json"],
                               stdin=stdin, stdout=stdout, stderr=subprocess.DEVNULL)
            result = load(raw, {}) or {}
            if isinstance(result, list):
                result = ([r for r in result if isinstance(r, dict) and r.get("type") == "result"] or [{}])[-1]
            usd = float(result.get("total_cost_usd") or 0)
            cost += usd
            record_spend(usd)
            answer = os.path.join(private, "answer-%d.json" % attempt)
            with open(answer, "w") as f:
                json.dump(result.get("structured_output") or {}, f)
            shutil.rmtree(work, ignore_errors=True)
            subprocess.run(["git", "clone", "-q", "-b", branch, checkout, work], check=True)
            subprocess.run(["git", "-C", work, "remote", "remove", "origin"], check=True)
            log_json = os.path.join(private, "key-%d.json" % attempt)
            subprocess.run([sys.executable, "-I", os.path.join(HERE, "keyrun.py"), "run", work, app, log_json, "--patch", patch,
                            "--base-files", base, "--adapted", answer], check=True, stdout=subprocess.DEVNULL)
            res = load(log_json, {"result": "none"})
            shutil.rmtree(work, ignore_errors=True)
            if res.get("result") not in ("adapt-refused", "compile-error") or attempt == 2 or not spend_ok(ADAPT_USD):
                break
    finally:
        # The clones hold the key, built: never left beside the checkouts. The inputs and answers stay private, in LOGS.
        shutil.rmtree(os.path.join(private, "work"), ignore_errors=True)
    res["adaptCostUsd"] = round(cost, 4)
    with open(saved, "w") as f:
        json.dump(res, f, indent=1, sort_keys=True)
        f.write("\n")
    return res


def fixer_usage(record):
    steps = [s for s in record.get("steps", []) if s.get("name") == "fixer"]
    return (sum((s.get("inputTokens") or 0) + (s.get("outputTokens") or 0) for s in steps),
            round(sum(s.get("costUsd") or 0 for s in steps), 4), len(steps))


def score(out, keyrun=True):
    verdicts = load(os.path.join(HERE, "precheck.json"), {})
    manifest = load(os.path.join(HERE, "sealed", "manifest.json"), {})
    kept = [fid for fid, v in verdicts.items() if v.get("kept")]
    rows = []
    for fid in kept:
        m = manifest[fid]
        d = os.path.join(out, fid)
        tests = load(os.path.join(d, "tests.json"), {}) or {}
        approver = load(os.path.join(d, "approver", "summary.json"), {}) or {}
        answerer = load(os.path.join(d, "answerer", "summary.json"), {}) or {}
        row = {"id": fid, "key": m["key"], "app": m["app"],
               "keyFailsOnParentBy": (verdicts[fid].get("keyOnParent") or {}).get("result"),
               "tests": len(tests.get("tests") or []), "testsStatus": tests.get("status", "none"),
               "levels": sorted(set(t.get("level") for t in tests.get("tests") or [])),
               # Arm B's one slice lets the fixer run only its first test's target itself (check 4 runs them all).
               "targets": len(set(t.get("target") for t in tests.get("tests") or [])),
               "slices": len((load(os.path.join(d, "slices.json"), {}) or {}).get("slices") or []),
               "standIn": {k: approver.get(k) for k in ("kept", "changed", "missing", "rewritten", "costUsd")} if approver else None,
               # D471: the tests came from simulated answers, biased toward the key.
               "answers": "simulated" if answerer.get("simulated") else None,
               "answererCostUsd": answerer.get("costUsd") if answerer else None}
        for arm in ARMS:
            record = load(os.path.join(d, arm, "agent-run.json"))
            if record is None:
                row[arm] = None
                continue
            tokens, cost, calls = fixer_usage(record)
            green = (record.get("stop") or {}).get("reason") == "fixed"
            key = key_run(out, fid, m["app"], m["key"], arm, manifest) if keyrun else load(os.path.join(d, arm, "key-run.json"))
            right = bool(key) and key.get("result") == "passed"
            # D479: a key that only failed to compile, run again with its names adapted; counted apart.
            adapted = None
            if key and key.get("result") == "compile-error" and green:
                adapted = key_adapted(out, fid, m["app"], m["key"], arm, manifest) if keyrun else load(os.path.join(d, arm, "key-run-adapted.json"))
            row[arm] = {"keyAdapted": None if adapted is None else {k: adapted.get(k) for k in ("result", "ran", "passed", "failed", "refused", "adaptCostUsd")},
                        "rightNamesAdapted": bool(adapted) and adapted.get("result") == "passed",
                        "stop": (record.get("stop") or {}).get("reason"), "green": green,
                        "key": None if key is None else {k: key.get(k) for k in ("result", "ran", "passed", "failed")},
                        "right": right if key is not None else None, "wrongTests": green and key is not None and not right,
                        "tokens": tokens, "costUsd": cost, "fixerCalls": calls,
                        "slicesDone": sum(1 for s in record.get("slices") or [] if s.get("done"))}
        rows.append(row)
    return rows, bars(rows)


def bars(rows):
    n = len(rows)
    pending = [r["id"] for r in rows if any(r[a] is not None and r[a]["right"] is None for a in ARMS)]
    total = {}
    def biased(r):
        return r.get("answers") == "simulated"
    for arm in ARMS:
        ran = [r for r in rows if r[arm] is not None]
        total[arm] = {"ran": len(ran), "green": sum(1 for r in ran if r[arm]["green"]),
                      # D471: the unbiased count, which the bars use; the simulated answers' features apart, labelled biased.
                      "right": sum(1 for r in ran if r[arm]["right"] and not biased(r)),
                      "rightWithSimulated": sum(1 for r in ran if r[arm]["right"]),
                      "rightSimulated": [r["id"] for r in ran if r[arm]["right"] and biased(r)],
                      "wrongTests": sum(1 for r in ran if r[arm]["wrongTests"]),
                      # D479: right once the key's names are adapted to the arm's; apart, no bar.
                      "rightNamesAdapted": [r["id"] for r in ran if r[arm].get("rightNamesAdapted")],
                      # Plan.md's "right" is the key alone; a stopped arm whose branch passes it is counted, and shown here.
                      "rightNotGreen": sum(1 for r in ran if r[arm]["right"] and not r[arm]["green"]),
                      "costUsd": round(sum(r[arm]["costUsd"] for r in ran), 4)}
    both = [r for r in rows if r["A"] is not None and r["B"] is not None]
    tok = {arm: sum(r[arm]["tokens"] for r in both) for arm in ARMS}
    a_all = total["A"]["right"]
    # Bar 2 compares like with like: the features both arms ran, for both the count and the tokens.
    a, b = (sum(1 for r in both if r[arm]["right"] and not biased(r)) for arm in ARMS)
    if pending:
        bar1 = bar2 = ("pending", "the key hasn't run on %s" % ", ".join(pending))
    else:
        bar1 = (("passed" if a_all >= BAR_RIGHT else "failed"),
                "arm A right by the key on %d of %d features (bar: at least %d of %d)%s" % (a_all, n, BAR_RIGHT, BAR_OF,
                    "; with simulated answers %d of %d (biased toward the key, no bar)" % (total["A"]["rightWithSimulated"], n)
                    if any(biased(r) for r in rows) else ""))
        if not both:
            bar2 = ("pending", "no feature ran both arms")
        elif a > b:
            bar2 = ("passed", "A right on %d, B on %d, of the %d features both ran" % (a, b, len(both)))
        elif a == b and tok["A"] < tok["B"]:
            bar2 = ("passed", "both right on %d; A's fixers used %d tokens, B's %d" % (a, tok["A"], tok["B"]))
        else:
            bar2 = ("failed", "A right on %d, B on %d; tokens A %d, B %d, over the %d features both ran: the slicer's default "
                    "becomes one slice per feature (D343)" % (a, b, tok["A"], tok["B"], len(both)))
    return {"features": n, "arms": total, "tokensBothRan": tok, "featuresBothRan": len(both),
            "bar1": {"verdict": bar1[0], "why": bar1[1]}, "bar2": {"verdict": bar2[0], "why": bar2[1]},
            "simulated": [r["id"] for r in rows if biased(r)],
            "standInChanged": sum((r["standIn"] or {}).get("changed") or 0 for r in rows),
            "standInMissing": sum((r["standIn"] or {}).get("missing") or 0 for r in rows)}


def markdown(rows, result):
    def cell(x):
        if x is None:
            return "not run"
        key = (x["key"] or {}).get("result", "not run")
        adapted = (x.get("keyAdapted") or {}).get("result")
        return "%s, key %s%s%s" % ("green" if x["green"] else x["stop"], key, "; names adapted: %s" % adapted if adapted else "",
                                   " (wrong tests)" if x["wrongTests"] else "")
    lines = ["# D426 (5): features through the loop", "",
             "| feature | tests (levels) | stand-in | slices | A | B | A tokens | B tokens | key on the parent |",
             "|---|---|---|---|---|---|---|---|---|"]
    for r in rows:
        s = r["standIn"] or {}
        lines.append("| %s %s%s | %d %s (%s) | %s | %d | %s | %s | %s | %s | %s |" % (
            r["id"], r["key"], " (answers: simulated, biased)" if r.get("answers") == "simulated" else "", r["tests"], r["testsStatus"], ", ".join(l for l in r["levels"] if l) or "-",
            "%s kept, %s changed, %s missing" % (s.get("kept"), s.get("changed"), s.get("missing")) if s else "-",
            r["slices"], cell(r["A"]), cell(r["B"]),
            r["A"]["tokens"] if r["A"] else "-", r["B"]["tokens"] if r["B"] else "-", r["keyFailsOnParentBy"]))
    t = result["arms"]
    lines += ["", "| arm | ran | green | right by the key | wrong tests | fixer cost | right with simulated answers (biased, D471) |",
              "|---|---|---|---|---|---|---|"]
    for arm in ARMS:
        lines.append("| %s | %d | %d | %d | %d | $%.2f | %d%s |" % (arm, t[arm]["ran"], t[arm]["green"], t[arm]["right"], t[arm]["wrongTests"], t[arm]["costUsd"],
                     t[arm]["rightWithSimulated"], " (%s: biased toward the key)" % ", ".join(t[arm]["rightSimulated"]) if t[arm]["rightSimulated"] else ""))
    adapted = sorted(set(t["A"]["rightNamesAdapted"] + t["B"]["rightNamesAdapted"]))
    if any(r[a] and r[a].get("keyAdapted") for r in rows for a in ARMS):
        lines += ["", "**Names adapted (D479):** a key that failed only to compile was run again with its names changed to the arm's, "
                  "code checking that no literal, test case or assertion changed. Right with names adapted: %s (counted apart, no bar)." % (
                      ", ".join(adapted) if adapted else "none")]
    if result["simulated"]:
        lines += ["", "**Answers simulated (D471):** %s. Their tests were written from answers by a stand-in who saw the developers' "
                  "commit, so a right result there is biased toward the key: \"right by the key\" and the bars leave them out. "
                  "Right by the key, arm A: %d of %d unbiased; %d of %d with simulated answers." % (
                      ", ".join(result["simulated"]), t["A"]["right"], result["features"], t["A"]["rightWithSimulated"], result["features"])]
    lines += ["", "- **Bar 1 (D426 works):** %s: %s." % (result["bar1"]["verdict"], result["bar1"]["why"]),
              "- **Bar 2 (slicing stays):** %s: %s." % (result["bar2"]["verdict"], result["bar2"]["why"]),
              "- **Reported:** the stand-in changed %d tests and named %d missing; wrong tests A %d, B %d; right by the key "
              "but not green A %d, B %d (counted as right, as plan.md defines it); features whose tests span more than one "
              "target (arm B's fixer can run only the first) %d. A key that fails on the parent by a compile error needs "
              "names the ticket may not give." % (
                  result["standInChanged"], result["standInMissing"], t["A"]["wrongTests"], t["B"]["wrongTests"],
                  t["A"]["rightNotGreen"], t["B"]["rightNotGreen"], sum(1 for r in rows if r["targets"] > 1))]
    return "\n".join(lines) + "\n"


def main(argv):
    args = [a for a in argv if not a.startswith("--")]
    if len(args) != 1 or any(a not in ("--no-keyrun",) for a in argv if a.startswith("--")):
        sys.exit(__doc__)
    out = os.path.abspath(args[0])
    rows, result = score(out, keyrun="--no-keyrun" not in argv)
    md = markdown(rows, result)
    with open(os.path.join(out, "score.json"), "w") as f:
        json.dump({"features": rows, "result": result}, f, indent=1, sort_keys=True)
        f.write("\n")
    with open(os.path.join(out, "score.md"), "w") as f:
        f.write(md)
    sys.stdout.write(md)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
