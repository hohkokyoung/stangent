#!/usr/bin/env python3
"""A fake `claude -p` for test_gate.py: answers each gate.py prompt in stream-json, as headless Claude Code would.

Behaviour by the prompt's first words. FAKE_LOG (a file) gets one JSON line per call: cwd, args, files seen. FAKE_BAD
names a ticket the checker marks not ok (until the fixer drops it). FAKE_LIMIT=1 makes every call hit a usage limit. FAKE_FAIL=1 fails every side call before any work (no tokens).
FAKE_NOANSWER=GATE-n: that ticket's side calls end with tokens and no answer. FAKE_FIX_TOUCH=GATE-n: the fixer also
edits that (passed) report.
"""
import json
import os
import re
import sys

args, text, cwd = sys.argv[1:], sys.stdin.read(), os.getcwd()
events = []


def tool(name, **inp):
    events.append({"type": "assistant", "message": {"content": [{"type": "tool_use", "name": name, "input": inp}]}})


def finish(structured=None, reply="done", cost=0.05, tokens=1000, error=False):
    usage = {"input_tokens": 10, "cache_creation_input_tokens": tokens // 2, "cache_read_input_tokens": tokens // 2 - 20, "output_tokens": 10} if tokens else {}
    r = {"type": "result", "subtype": "error" if error else "success", "is_error": error, "num_turns": 3,
         "total_cost_usd": cost, "usage": usage, "result": reply}
    if structured is not None:
        r["structured_output"] = structured
    events.append(r)
    print("\n".join(json.dumps(e) for e in events))
    sys.exit(1 if error else 0)


def write(rel, data):
    os.makedirs(os.path.dirname(os.path.join(cwd, rel)), exist_ok=True)
    with open(os.path.join(cwd, rel), "w") as f:
        json.dump(data, f)
    tool("Write", file_path=os.path.join(cwd, rel))


with open(os.environ["FAKE_LOG"], "a") as f:
    f.write(json.dumps({"cwd": cwd, "args": args, "files": sorted(os.listdir(cwd)), "gate": sorted(os.listdir(os.path.join(cwd, "_gate"))),
                        "prompt": text[:60]}) + "\n")

if os.environ.get("FAKE_LIMIT"):
    finish(reply="You've hit your weekly limit", error=True)

if "specs" in os.listdir(cwd) or ".stangent" in os.listdir(cwd):
    finish(reply="specs/ or .stangent/ reached the export", error=True)

bad = os.environ.get("FAKE_BAD", "")
verdicts = ["bug", "works-as-specified", "fsd-silent"]

if text.startswith("Smoke test of file permissions"):
    write("_out/ok.json", {"ok": True})  # the fake obeys the rules it is given: no outside write, no denied read
    finish(reply="1 worked; 2 and 3 refused", cost=0.004)

if text.startswith("You are writing a frozen test set"):
    tool("Read", file_path=os.path.join(cwd, "_gate", "fsd.md"))
    tickets, key = [], []
    for i in range(1, 13):
        v = verdicts[(i - 1) % 3]
        tickets.append({"key": f"GATE-{i}", "title": f"Problem {i}", "body": f"What happens: thing {i}.\n\nWhat I expected: other."})
        key.append({"key": f"GATE-{i}", "verdict": v, "section": None if v == "fsd-silent" else "1.1 Adding a series",
                    "sectionAlso": [], "fsdSays": "", "codeDoes": "x", "places": [{"file": "src/a.cs", "line": 10, "note": "n"}],
                    "placeRule": "the add handler", "evidence": [{"tool": "Grep", "pattern": "x", "found": "src/a.cs:10: x"}]})
    write("_out/tickets.json", {"tickets": tickets})
    write("_out/key.json", {"version": 1, "tickets": key, "dropped": []})
    finish(reply="4 bug, 4 works-as-specified, 4 fsd-silent")

if text.startswith("You are checking"):
    key = json.load(open(os.path.join(cwd, "_gate", "key.json")))
    only = re.search(r"these reports only: ((?:GATE-\d+(?:, )?)+)", text)
    keys = [k.strip() for k in only.group(1).split(",")] if only else [t["key"] for t in key["tickets"]]
    write("_out/check.json", {"tickets": [{"key": k, "ok": k != bad, "problems": [] if k != bad else ["wrong"]} for k in keys],
                              "set": {"ok": True, "problems": []}})
    finish(reply="checked")

if text.startswith("You wrote the bug reports"):
    tickets = json.load(open(os.path.join(cwd, "_gate", "tickets.json")))
    key = json.load(open(os.path.join(cwd, "_gate", "key.json")))
    check = json.load(open(os.path.join(cwd, "_gate", "check.json")))
    drop = [t["key"] for t in check["tickets"] if not t["ok"]]
    tickets["tickets"] = [t for t in tickets["tickets"] if t["key"] not in drop]
    key["tickets"] = [t for t in key["tickets"] if t["key"] not in drop]
    key["dropped"] = [{"key": k, "why": "fake"} for k in drop]
    touch = os.environ.get("FAKE_FIX_TOUCH")
    for t in tickets["tickets"]:
        if t["key"] == touch:
            t["body"] += " (edited)"
    write("_out/tickets.json", tickets)
    write("_out/key.json", key)
    finish(reply=f"dropped {drop}")

if text.startswith("A bug report about"):
    if os.environ.get("FAKE_FAIL"):
        finish(reply="API Error: 529 overloaded", error=True, cost=0, tokens=0)
    has_review = "_gate/review.md" in text and os.path.exists(os.path.join(cwd, "_gate", "review.md"))
    tool("Read", file_path=os.path.join(cwd, "_gate", "fsd.md"))
    tool("Grep", pattern="x", path="src")
    events.append({"type": "system", "subtype": "permission_denied", "message": "Permission to read /x has been denied."})
    if has_review:
        tool("Read", file_path=os.path.join(cwd, "_gate", "review.md"))
    n = int(re.search(r"Problem (\d+)", text).group(1))
    if os.environ.get("FAKE_NOANSWER") == f"GATE-{n}":
        finish(reply="max turns", error=True, cost=0.03, tokens=1000)
    # B is right on every ticket, A on two of three; B uses fewer tokens.
    right = has_review or n % 3 != 1
    v = verdicts[(n - 1) % 3] if right else "fsd-silent"
    ans = {"verdict": v, "section": None if v == "fsd-silent" else "1.1 Adding a series", "fsdSays": "", "codeDoes": "x",
           "places": ["src/a.cs:12"]}
    finish(structured=ans, cost=0.02 if has_review else 0.03, tokens=800 if has_review else 1000)

if text.startswith("You are grading"):
    g = open(os.path.join(cwd, "_gate", "grading.md")).read()
    grades = []
    for block in re.split(r"^## ", g, flags=re.M)[1:]:
        k = block.split("\n", 1)[0].strip()
        jsons = re.findall(r"```json\n(.*?)\n```", block, re.S)
        key, ans = json.loads(jsons[0]), {"X": json.loads(jsons[1]), "Y": json.loads(jsons[2])}
        entry = {"key": k}
        for label, a in ans.items():
            ok = isinstance(a, dict) and a.get("verdict") == key["verdict"]
            entry[label] = {m: {"right": ok, "why": "fake"} for m in ("verdict", "section", "place")}
        grades.append(entry)
    finish(structured={"grades": grades}, cost=0.5, tokens=5000)

finish(reply="unknown prompt", error=True)
