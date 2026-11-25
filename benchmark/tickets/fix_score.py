"""D345's score: does the ticket bundle help the fix loop fix a bug? Side A (--context ticket) against side B (--context
bundle) on the bugs fix_test.sh ran. All code, no AI; the one judgement (is a green fix clean, or a patch over the
symptom, SONB-18) is a fresh agent's, read from fix-test/judgments.json when it's there.

Per bug and side, from agent-run.json: green (stopped `fixed`: the saved test passes and no other test in its project
newly fails, D105), test reach, the files edited against the developer's fix (answer-key.json), the fixer's tokens and
cost. The frozen bar (D345): B passes with at least 2 more of the bugs clean and green and tokens within 10% of A, or
the same count for at least 10% fewer tokens. Until every green fix is judged, the bar is `pending`.

usage: python3 -I fix_score.py <clone> <tickets dir> [--test fix|skills|skills-fe|skills-learned|value] [--judge-prep] [--judge-apply <marks.json>]
--judge-prep writes fix-test/judge/<side>-<KEY>.md for every green fix not yet judged: the ticket's summary, the
developer's diff and the agent's, for the fresh agent to mark `clean` or `symptom` in judgments.json
({"A": {"SONB-14": "clean"}, "B": {...}}). It changes nothing else.
--test skills (D434, skills_test.sh): side A without the repo's skills, side B with, in skills-test/; the same bar plus
"B never less green". Its --judge-prep is blind: each green fix goes to skills-test/judge/<id>.md under a shuffled id with
no side, the key in skills-test/blind-key.json (outside the judge's folder); the judge writes {"<id>": {"mark": "clean" or
"symptom", "why": "..."}} and --judge-apply <that file> maps the marks back into judgments.json and judgments-why.json.
--test skills-fe (D440): the same harness on the repo's browser-proven bugs, in skills-test-fe/, with its own bar: B >= A + 1
clean and green with tokens at most 125% of A's (a pack that fits gets read, and that costs), or the same count for >= 10%
fewer, never less green.
--test skills-learned (D439, skills_test.sh --set learned): side B holds only skills learned from the code, in
skills-test-learned/; the same bar, and a B fix counts toward B's gain over A only if that run read a learned skill (its
skills-read.json lists a .claude/skills/ file), so run-to-run luck can't pass it.
--test value (D458, value_test.sh): the three bugs whose fixes missed a second place, B with the value path against D435's A
runs copied in, in value-test/; blind as the skills gate; the bar: B >= 2 of 3 clean and green (D460).
out: <test dir>/score.json and <test dir>/score.md
"""
import json
import os
import random
import subprocess
import sys

BAR_MORE = 2          # B needs at least this many more clean-and-green bugs …
TOKENS_WITHIN = 0.10  # … with tokens no more than 10% over A's,
TOKENS_FEWER = 0.10   # or the same count for at least 10% fewer.

# What each test compares; D345's fix test is the default.
TESTS = {
    "fix": {"dir": "fix-test", "title": "D345 fix test: does the bundle help a fix?", "labels": ("A · ticket", "B · bundle"),
            "rule": "B >= A + 2 clean and green with tokens within 10%, or the same count for >= 10% fewer tokens (D345)",
            "fail": "the fixer gets only the finder's files and the failing test (D345)", "greenFloor": False, "blind": False},
    "skills": {"dir": "skills-test", "title": "D434 skills gate: do the repo's skills help a fix?", "labels": ("A · without skills", "B · with skills"),
               "rule": "B >= A + 2 clean and green with tokens within 10%, or the same count for >= 10% fewer tokens, and B never less green than A (D434)",
               "fail": "pinned packs stay out of Stangent's agents' input, listed as left out (D434)", "greenFloor": True, "blind": True},
    "skills-fe": {"dir": "skills-test-fe", "title": "D440 frontend skills gate: do the packs help fix browser-proven bugs?",
                  "labels": ("A · without skills", "B · with skills"), "more": 1, "within": 0.25,
                  "rule": "B >= A + 1 clean and green with tokens at most 125% of A's, or the same count for >= 10% fewer tokens, and B never less green than A (D440)",
                  "fail": "D437 stands: pinned packs stay out of Stangent's agents' input (D440)", "greenFloor": True, "blind": True},
    "skills-learned": {"dir": "skills-test-learned", "title": "D439 learned-skills gate: do skills learned from the code help a fix?",
                       "labels": ("A · without skills", "B · learned skills"),
                       "rule": "B >= A + 2 clean and green with tokens within 10%, or the same count for >= 10% fewer tokens, B never less green than A, and a B fix counts toward the gain only if that run read a learned skill (D439)",
                       "fail": "learned skills don't go to the fixer for backend bugs; they stay for PR review (D438, D439)",
                       "greenFloor": True, "blind": True, "needRead": True},
    "value": {"dir": "value-test", "title": "D458: does \"Where the value goes\" make the fixer fix the second place?",
              "labels": ("A · D435's run, before D458", "B · with the value path"),
              "rule": "B >= 2 of the 3 bugs clean and green, judged blind beside A's fixes; tokens reported, not gated (D460, set before the run)",
              "fail": "the list alone doesn't make the fixer fix the second place on these bugs", "greenFloor": False, "blind": True,
              "minClean": 2},
    "value-look": {"dir": "value-test-look", "title": "D461: does the second look after green make the fixer fix the second place?",
                   "labels": ("A · D435's run, before D458", "B · with the value path and the second look"),
                   "rule": "B >= 2 of the 3 bugs clean and green, judged blind beside A's fixes; tokens reported, not gated (D461, set before the run)",
                   "fail": "the second look doesn't make the fixer fix the second place on these bugs", "greenFloor": False, "blind": True,
                   "minClean": 2},
    "value-look2": {"dir": "value-test-look2", "title": "D463: with the look's retry covering its re-check, does the fixer fix the second place?",
                    "labels": ("A · D435's run, before D458", "B · value path, second look, D463's retry"),
                    "rule": "B >= 2 of the 3 bugs clean and green, judged blind beside A's fixes; tokens reported, not gated (D463, set before the run)",
                    "fail": "the second look with its retry still doesn't make the fixer fix the second place on these bugs", "greenFloor": False, "blind": True,
                    "minClean": 2},
    "value-look3": {"dir": "value-test-look3", "title": "D465: with the ticket in the look's input, does the fixer keep the second place's fix?",
                    "labels": ("A · D435's run, before D458", "B · value path, second look with the ticket"),
                    "rule": "B >= 2 of the 3 bugs clean and green, judged blind beside A's fixes; tokens reported, not gated (D465, set before the run)",
                    "fail": "with the ticket in its input, the second look still doesn't keep the second place's fix on these bugs", "greenFloor": False, "blind": True,
                    "minClean": 2},
    "value-nine": {"dir": "value-test-nine", "title": "D466 follow-up: does the second look leave the nine already-clean D345 fixes clean?",
                   "labels": ("A · D435's run, before D458", "B · value path, second look with the ticket"),
                   "rule": "B never less green than A, and at least as many clean and green, judged blind beside A's fixes; tokens reported, not gated (D467, set before the run)",
                   "fail": "the second look turns some clean fixes worse", "greenFloor": True, "blind": True, "noWorse": True},
}
TEST = TESTS["fix"]


def load(path, default=None):
    try:
        with open(path, encoding="utf-8") as f:
            return json.load(f)
    except (OSError, ValueError):
        return default


def git(clone, *args):
    return subprocess.run(["git", "-C", clone, *args], capture_output=True, text=True, check=False).stdout


def run_row(run, fix_files, judgment, skills_read=None):
    checks = {c["name"]: c["result"] for c in run.get("checks", []) if c.get("round") == max((x.get("round", 1) for x in run.get("checks", [])), default=1)}
    fixer = [s for s in run.get("steps", []) if s["name"] == "fixer"]
    edited = set(run.get("edited", []))
    dev = set(fix_files)
    # Green only when the proof's test was shown to reach the change (D346 step 3): "fixed, reach not checked" isn't.
    fixed = run["stop"]["reason"] == "fixed"
    green = fixed and checks.get("test-reach") == "passed"
    return {
        "stop": run["stop"]["reason"] if green or not fixed else "fixed-reach-not-checked",
        "green": green,
        "testReach": checks.get("test-reach"),
        "calls": len(fixer),
        "tokens": sum((s.get("inputTokens") or 0) + (s.get("outputTokens") or 0) for s in fixer),
        "costUsd": round(sum(s["costUsd"] for s in fixer), 4),
        "edited": sorted(edited),
        "devFiles": sorted(dev),
        "sharedFiles": len(edited & dev),
        "filesRecall": round(len(edited & dev) / len(dev), 3) if dev else None,
        "filesPrecision": round(len(edited & dev) / len(edited), 3) if edited else None,
        "outsideReach": run.get("outsideReach", []),
        "judgment": judgment if green else None,
        "skillsRead": [p for p in (skills_read or []) if p.startswith(".claude/skills/")],
    }


def side_total(rows):
    green = [r for r in rows.values() if r["green"]]
    return {
        "runs": len(rows),
        "green": len(green),
        "clean": sum(1 for r in green if r["judgment"] == "clean"),
        "symptom": sum(1 for r in green if r["judgment"] == "symptom"),
        "unjudged": sum(1 for r in green if r["judgment"] not in ("clean", "symptom")),
        "tokens": sum(r["tokens"] for r in rows.values()),
        "costUsd": round(sum(r["costUsd"] for r in rows.values()), 2),
        "touchesAFixFile": sum(1 for r in rows.values() if r["sharedFiles"] > 0),
    }


def bar(a, b):
    if TEST.get("noWorse"):
        if b["unjudged"] or a["unjudged"]:
            return "pending", f"{a['unjudged'] + b['unjudged']} green fix(es) not yet judged clean or symptom"
        ratio = b["tokens"] / a["tokens"] if a["tokens"] else 0
        verdict = "passed" if b["green"] >= a["green"] and b["clean"] >= a["clean"] else "failed"
        return verdict, f"B {b['clean']} clean and {b['green']} green of {b['runs']} (A {a['clean']} and {a['green']}), tokens {ratio:.0%} of A's" + ("" if verdict == "passed" else f": {TEST['fail']}")
    if "minClean" in TEST:
        if b["unjudged"]:
            return "pending", f"{b['unjudged']} green fix(es) not yet judged clean or symptom"
        ratio = b["tokens"] / a["tokens"] if a["tokens"] else 0
        verdict = "passed" if b["clean"] >= TEST["minClean"] else "failed"
        return verdict, f"B {b['clean']} of {b['runs']} clean and green (A {a['clean']}), tokens {ratio:.0%} of A's" + ("" if verdict == "passed" else f": {TEST['fail']}")
    if TEST["greenFloor"] and b["green"] < a["green"]:
        return "failed", f"B {b['green']} green vs A {a['green']}: B may never be less green; {TEST['fail']}"
    if a["unjudged"] or b["unjudged"]:
        return "pending", f"{a['unjudged'] + b['unjudged']} green fix(es) not yet judged clean or symptom"
    if not a["tokens"]:
        return "pending", "side A used no tokens: nothing to compare against"
    ratio = b["tokens"] / a["tokens"]
    if b["clean"] >= a["clean"] + TEST.get("more", BAR_MORE) and ratio <= 1 + TEST.get("within", TOKENS_WITHIN):
        return "passed", f"B {b['clean']} clean and green vs A {a['clean']}, tokens {ratio:.0%} of A's"
    if b["clean"] == a["clean"] and ratio <= 1 - TOKENS_FEWER:
        return "passed", f"same count ({b['clean']}) for {1 - ratio:.0%} fewer tokens"
    return "failed", f"B {b['clean']} clean and green vs A {a['clean']}, tokens {ratio:.0%} of A's: {TEST['fail']}"


def judge_prep(clone, tickets, out, key_of, answer, runs, judgments):
    folder = os.path.join(out, "judge")
    os.makedirs(folder, exist_ok=True)
    written = 0
    pending = []
    for side, rows in runs.items():
        for key, (run, n) in rows.items():
            reach = [c["result"] for c in run.get("checks", []) if c["name"] == "test-reach"]
            if run["stop"]["reason"] != "fixed" or reach[-1:] != ["passed"] or judgments.get(side, {}).get(key) in ("clean", "symptom"):
                continue
            issue = answer["issues"][n]
            dev = git(clone, "diff", issue["parent"], issue["fixCommit"])
            mine = ""
            patch = os.path.join(out, side, key, "fix.patch")
            if os.path.exists(patch):
                with open(patch, encoding="utf-8", errors="replace") as f:
                    mine = f.read()
            summary = (load(os.path.join(clone, ".stangent", "tickets", key, "ticket.json"), {}) or {}).get("ticket", {}).get("summary", "")
            if TEST["blind"]:
                pending.append((side, key, summary, dev, mine))
                continue
            with open(os.path.join(folder, f"{side}-{key}.md"), "w", encoding="utf-8") as f:
                f.write(f"# {key}: {summary}\n\nBoth diffs make the bug's failing test pass. Is the agent's a fix of the cause "
                        "(`clean`), or a patch over the symptom that leaves the bug (`symptom`)? Judge the agent's against "
                        "the developer's; a different fix can still be clean.\n\n"
                        f"## The developer's fix\n\n```diff\n{dev}\n```\n\n## The agent's fix (side {side})\n\n```diff\n{mine}\n```\n")
            written += 1
    if TEST["blind"] and pending:
        # Shuffled under ids with no side; the key stays outside the judge's folder (D359's blind marking, in code).
        key_path = os.path.join(out, "blind-key.json")
        blind = load(key_path, {}) or {}
        used = set(blind)
        rng = random.SystemRandom()
        rng.shuffle(pending)
        for side, key, summary, dev, mine in pending:
            fid = f"fix-{rng.randrange(1000, 10000)}"
            while fid in used:
                fid = f"fix-{rng.randrange(1000, 10000)}"
            used.add(fid)
            blind[fid] = {"side": side, "key": key}
            with open(os.path.join(folder, f"{fid}.md"), "w", encoding="utf-8") as f:
                f.write(f"# {fid} · {key}: {summary}\n\nBoth diffs make the bug's failing test pass. Is the agent's a fix of the cause "
                        "(`clean`), or a patch over the symptom that leaves the bug, or part of it, in place (`symptom`)? Judge the "
                        "agent's against the developer's; a different fix can still be clean. The same bug may appear under more "
                        "than one id: judge each on its own.\n\n"
                        f"## The developer's fix\n\n```diff\n{dev}\n```\n\n## The agent's fix\n\n```diff\n{mine}\n```\n")
            written += 1
        with open(key_path, "w", encoding="utf-8") as f:
            json.dump(blind, f, indent=2, sort_keys=True)
            f.write("\n")
    print(f"judge-prep: {written} file(s) in {folder}", file=sys.stderr)


def judge_apply(out, marks_path):
    """The blind judge's marks, mapped back to sides and bugs through blind-key.json; an id not in the key is refused."""
    blind = load(os.path.join(out, "blind-key.json"), {}) or {}
    marks = load(marks_path)
    if not isinstance(marks, dict) or not marks:
        sys.exit(f"judge-apply: {marks_path} isn't a JSON object of id -> mark")
    judgments = load(os.path.join(out, "judgments.json"), {}) or {}
    why = load(os.path.join(out, "judgments-why.json"), {}) or {}
    why.setdefault("why", {})
    for fid, m in marks.items():
        if fid not in blind:
            sys.exit(f"judge-apply: {fid} isn't in blind-key.json")
        mark, reason = (m, "") if isinstance(m, str) else (m.get("mark"), m.get("why", ""))
        if mark not in ("clean", "symptom"):
            sys.exit(f"judge-apply: {fid}'s mark is {mark!r}, not clean or symptom")
        side, key = blind[fid]["side"], blind[fid]["key"]
        judgments.setdefault(side, {})[key] = mark
        why["why"][f"{side} {key}"] = f"{mark}: {reason}".rstrip(": ")
    for name, data in (("judgments.json", judgments), ("judgments-why.json", why)):
        with open(os.path.join(out, name), "w", encoding="utf-8") as f:
            json.dump(data, f, indent=2, sort_keys=True)
            f.write("\n")
    print(f"judge-apply: {len(marks)} mark(s) applied", file=sys.stderr)


def main():
    global TEST
    args = sys.argv[1:]
    if "--test" in args:
        i = args.index("--test")
        if i + 1 >= len(args) or args[i + 1] not in TESTS:
            sys.exit(f"--test takes one of {', '.join(TESTS)}")
        TEST = TESTS[args[i + 1]]
        del args[i:i + 2]
    apply = None
    if "--judge-apply" in args:
        i = args.index("--judge-apply")
        if i + 1 >= len(args):
            sys.exit("--judge-apply takes the judge's marks file")
        apply = args[i + 1]
        del args[i:i + 2]
    if len(args) < 2:
        print(__doc__.split("usage: ")[1].split("\n")[0], file=sys.stderr)
        sys.exit(2)
    clone, tickets = args[0], args[1]
    out = os.path.join(tickets, TEST["dir"])
    if apply:
        judge_apply(out, apply)
        return
    answer = load(os.path.join(tickets, "answer-key.json"))
    keys = load(os.path.join(tickets, "jira-keys.json"), {})
    issue_of = {k: n for n, k in keys.items()}
    judgments = load(os.path.join(out, "judgments.json"), {}) or {}
    runs = {}
    for side in ("A", "B"):
        runs[side] = {}
        folder = os.path.join(out, side)
        if not os.path.isdir(folder):
            continue
        for key in sorted(os.listdir(folder)):
            run = load(os.path.join(folder, key, "agent-run.json"))
            if run is not None and key in issue_of:
                runs[side][key] = (run, issue_of[key], load(os.path.join(folder, key, "skills-read.json"), []))
    if "--judge-prep" in args:
        judge_prep(clone, tickets, out, issue_of, answer, {side: {k: v[:2] for k, v in r.items()} for side, r in runs.items()}, judgments)
        return
    rows = {side: {key: run_row(run, answer["issues"][n]["files"], judgments.get(side, {}).get(key), read) for key, (run, n, read) in r.items()} for side, r in runs.items()}
    # Only bugs both sides ran are compared: a partial or resumed run mustn't weigh one side with more bugs.
    both = sorted(set(rows["A"]) & set(rows["B"]))
    a, b = (side_total({k: v for k, v in rows[side].items() if k in both}) for side in ("A", "B"))
    if TEST.get("needRead"):
        # D439: a B fix clean where A's wasn't counts only if that B run read a learned skill.
        unread = [k for k in both if rows["B"][k]["green"] and rows["B"][k]["judgment"] == "clean"
                  and rows["A"][k]["judgment"] != "clean" and not rows["B"][k]["skillsRead"]]
        b["cleanUncounted"] = unread
        b["readASkill"] = sum(1 for k in both if rows["B"][k]["skillsRead"])
    verdict, why = bar(a, dict(b, clean=b["clean"] - len(b.get("cleanUncounted", [])))) if both else ("pending", "no bug has both sides recorded")
    score = {
        "bar": {"result": verdict, "why": why, "rule": TEST["rule"]},
        "bothSides": len(both), "A": a, "B": b, "bugs": {key: {"A": rows["A"].get(key), "B": rows["B"].get(key)} for key in sorted(set(rows["A"]) | set(rows["B"]))},
    }
    with open(os.path.join(out, "score.json"), "w", encoding="utf-8") as f:
        json.dump(score, f, indent=2, sort_keys=True)
        f.write("\n")
    lines = [f"# {TEST['title']}\n", f"**Bar: {verdict}.** {why}.\n",
             "| side | runs | green | clean | symptom | unjudged | touches a fix file | tokens | cost |", "|---|---|---|---|---|---|---|---|---|"]
    for name, t in zip(TEST["labels"], (a, b)):
        lines.append(f"| {name} | {t['runs']} | {t['green']} | {t['clean']} | {t['symptom']} | {t['unjudged']} | {t['touchesAFixFile']} | {t['tokens']:,} | ${t['costUsd']:.2f} |")
    if TEST.get("needRead"):
        lines += ["", f"B runs that read a learned skill: {b['readASkill']} of {b['runs']}. B clean fixes not counted (no skill read): {', '.join(b['cleanUncounted']) or 'none'}."]
    lines += ["", "| bug | A | B |", "|---|---|---|"]
    for key in sorted(score["bugs"]):
        cell = lambda r: "—" if r is None else f"{r['stop']}{' · ' + r['judgment'] if r['judgment'] else ''} · {r['sharedFiles']}/{len(r['devFiles'])} files · {r['tokens']:,} tok" + (f" · read {len(r['skillsRead'])} skill(s)" if r.get("skillsRead") else "")
        lines.append(f"| {key} | {cell(score['bugs'][key]['A'])} | {cell(score['bugs'][key]['B'])} |")
    with open(os.path.join(out, "score.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
    print(json.dumps(score["bar"]))


if __name__ == "__main__":
    main()
