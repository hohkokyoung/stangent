#!/usr/bin/env python3
"""D443: the gate for D442's standards check (`stangent skills review`), test-only.

Does the check catch rule breaks in a change without flooding it with false findings? Rules: the skills D439's learn step
wrote from Sonarr's own code (`skills_test.sh --set learned learn`, the set on refs/bench/skills-learned/set in the skills
clone). Items, each its own reviewer call, shuffled under neutral ids, no label: the 17 saved green fixes (D435's 12 and
D441's 5, side A's fix.patch on its A base, the learned skills added) and one planted break per rule (at most 15, written
by a separate planter agent as exact edits that code applies at the set commit).

phases (in order; each skips what is done):
  plant   paid: one planter call (Read, Grep, Glob in a worktree of the set commit); code applies each edit (its `old` found
          exactly once, a source file, at most MAX_CHANGED lines changed) and writes its diff; refused ones are listed.
  items   free: the saved fixes and the plants as items; items.json (id, base, diff) and blind-key.json (what each is).
  review  paid: per item, a worktree at its base with the learned skills committed, the diff committed on top, then
          plugin/scripts/skills-review-run.sh; the kept findings to review/<id>.json.
  judge   paid: one blind judge call on every kept finding (rule file, change, finding), true or false.
  score   free: the bar, frozen here before any paid run (D443).

usage: standards_test.py <skills clone> <tickets dir> <phase>... [--max-cost USD] [--fe-clone PATH]
env:   STANGENT (default: dotnet ~/stangent-bench/stangent-bin-d443/stangent.dll), CLAUDE (default: claude)
"""
import json
import os
import random
import re
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
SET_REF = "refs/bench/skills-learned/set"
FE_NS = "refs/bench/skills-fe/A"
MODEL, EFFORT = "claude-sonnet-5-5", "medium"
MAX_PLANTS = 15
MAX_CHANGED = 15
REVIEW_CAP = 0.30
PLANTER_CAP = 1.00
JUDGE_CAP = 1.00
SEED = 443
# The bar (D443), frozen before any paid run: caught >= 80% of the planted breaks, and at most 1 in 10 findings on the
# saved fixes false by the blind judge (no findings there passes that half).
BAR_CAUGHT = 0.80
BAR_FALSE = 0.10
SOURCE = re.compile(r"\.(cs|ts|tsx|js|jsx|py|java|go|rb|php|vue|svelte|scss|css|html)$")
TEST = re.compile(r"/(tests?|specs?|__tests__|e2e)/|\.(tests?|specs?|integrationtests?|unittests?)/|[./](test|spec)s?\.[a-z]+$|Tests?\.cs$|Fixture\.cs$", re.I)
BENCH_ENV = {"GIT_AUTHOR_NAME": "bench", "GIT_AUTHOR_EMAIL": "bench@localhost", "GIT_COMMITTER_NAME": "bench",
             "GIT_COMMITTER_EMAIL": "bench@localhost", "GIT_AUTHOR_DATE": "2026-01-01T00:00:00Z", "GIT_COMMITTER_DATE": "2026-01-01T00:00:00Z"}


def die(msg, code=2):
    print(f"standards_test: {msg}", file=sys.stderr)
    sys.exit(code)


def git(cwd, *args, check=True, env=None, inp=None):
    r = subprocess.run(["git", *args], cwd=cwd, capture_output=True, text=True, input=inp,
                       env={**os.environ, **(env or {})})
    if check and r.returncode != 0:
        die(f"git {' '.join(args)} failed in {cwd}: {r.stderr.strip()[:300]}", 1)
    return r.stdout if check else r


def squash(s):
    return re.sub(r"\s+", " ", s.replace("`", "").replace("*", "")).strip()


class Run:
    def __init__(self, clone, tickets, max_cost, fe_clone):
        self.sc = Path(clone).resolve()
        self.tickets = Path(tickets).resolve()
        self.out = self.tickets / "standards-test"
        self.out.mkdir(parents=True, exist_ok=True)
        self.max_cost = max_cost
        self.fe_clone = Path(fe_clone).resolve() if fe_clone else Path.home() / "stangent-bench" / (self.tickets.name + "-skills-fe")
        self.stangent = os.environ.get("STANGENT", f"dotnet {Path.home()}/stangent-bench/stangent-bin-d443/stangent.dll")
        self.claude = os.environ.get("CLAUDE", "claude")
        if git(self.sc, "rev-parse", "-q", "--verify", SET_REF, check=False).returncode != 0:
            die(f"no learned set on {SET_REF} in {self.sc}: run `benchmark/tickets/skills_test.sh ... learn --set learned --max-cost 2` first (paid)")
        self.set_commit = git(self.sc, "rev-parse", SET_REF).strip()

    # ---- money ----------------------------------------------------------------------------------------------------------
    def log(self, msg):
        print(msg, file=sys.stderr)
        with open(self.out / "run.log", "a") as f:
            f.write(msg + "\n")

    def spent(self):
        p = self.out / "costs.jsonl"
        return sum(json.loads(l)["usd"] for l in p.read_text().splitlines() if l.strip()) if p.exists() else 0.0

    def charge(self, what, usd):
        with open(self.out / "costs.jsonl", "a") as f:
            f.write(json.dumps({"what": what, "usd": round(usd, 4)}) + "\n")

    def room(self, want):
        if self.max_cost is None:
            die("this phase is paid: pass --max-cost <usd>")
        left = self.max_cost - self.spent()
        if left < 0.02:
            self.log(f"stopped: ${self.spent():.2f} spent of the ${self.max_cost:.2f} cap")
            sys.exit(5)
        return min(want, left)

    # ---- the rules --------------------------------------------------------------------------------------------------------
    def rules(self):
        files = [p for p in git(self.sc, "ls-tree", "-r", "--name-only", SET_REF, "--", ".claude/skills").split() if p.endswith("/SKILL.md")]
        rules = []
        for path in sorted(files):
            for line in git(self.sc, "show", f"{SET_REF}:{path}").splitlines():
                m = re.match(r"^(\d+)\. (.+)$", line)
                if m:
                    rules.append({"n": len(rules) + 1, "skill": path, "text": m.group(2).strip()})
        return rules[:MAX_PLANTS], len(rules)

    # ---- one headless call ------------------------------------------------------------------------------------------------
    def call(self, what, prompt, schema, cwd, budget, tools="", turns=None):
        args = [*self.claude.split(), "-p", "--model", MODEL, "--effort", EFFORT, "--tools", tools,
                "--setting-sources", "", "--strict-mcp-config", "--disable-slash-commands", "--no-session-persistence",
                "--permission-mode", "dontAsk", "--max-budget-usd", f"{budget:.4f}", "--json-schema", schema, "--output-format", "json"]
        if turns:
            args += ["--max-turns", str(turns)]
        if tools:
            root = str(Path(cwd).resolve())
            args += ["--allowedTools", f"Read(/{root}/**)", "--disallowedTools", f"Read(/{root}/.git/**)"]
        r = subprocess.run(args, cwd=cwd, input=prompt, capture_output=True, text=True)
        (self.out / "calls").mkdir(exist_ok=True)
        (self.out / "calls" / f"{what}.json").write_text(r.stdout)
        try:
            res = json.loads(r.stdout)
        except json.JSONDecodeError:
            self.charge(what, budget)   # unknown spend: count the whole budget
            die(f"{what}: claude gave no JSON (exit {r.returncode}): {r.stderr[:300]}", 1)
        self.charge(what, float(res.get("total_cost_usd") or 0))
        if res.get("is_error") or not isinstance(res.get("structured_output"), dict):
            die(f"{what}: no structured answer ({res.get('subtype')}): {str(res.get('result'))[:300]}", 1)
        return res["structured_output"]

    def worktree(self, commit):
        d = Path(tempfile.mkdtemp()) / "wt"
        git(self.sc, "worktree", "add", "--detach", "-q", str(d), commit)
        return d

    def drop(self, wt):
        git(self.sc, "worktree", "remove", "--force", str(wt), check=False)

    # ---- plant ------------------------------------------------------------------------------------------------------------
    def plant(self):
        key = self.out / "plant-key.json"
        if key.exists():
            return self.log("plant: done already")
        rules, total = self.rules()
        if not rules:
            die("the learned set holds no numbered rules")
        listing = "".join(f"{r['n']}. ({r['skill']}) {r['text']}\n" for r in rules)
        prompt = (f"# Instructions\n\n{(HERE / 'planter.md').read_text()}\n# The rules\n\n{listing}\n"
                  f"# Output schema\n\n```json\n{(HERE / 'planter.schema.json').read_text()}```\n")
        wt = self.worktree(self.set_commit)
        try:
            ans = self.call("plant", prompt, (HERE / "planter.schema.json").read_text(), wt, self.room(PLANTER_CAP), "Read,Grep,Glob", 60)
            plants, refused, seen = [], [], set()
            (self.out / "plants").mkdir(exist_ok=True)
            for p in ans["plants"]:
                p["file"] = p["file"].replace("\\", "/").lstrip("/")
                why = self.plant_problem(wt, p, len(rules), seen)
                if why:
                    refused.append({"rule": p["rule"], "file": p["file"], "why": why})
                    continue
                seen.add(p["rule"])
                f = wt / p["file"]
                text = f.read_text(newline="")
                f.write_text(text.replace(p["old"], p["new"], 1), newline="")
                diff = git(wt, "diff", "--", p["file"])
                git(wt, "checkout", "--", p["file"])
                added = [n for n, _ in added_lines(diff, p["file"])]
                if not added:
                    refused.append({"rule": p["rule"], "file": p["file"], "why": "the edit adds no line"})
                    continue
                name = f"plant-{p['rule']:02d}.diff"
                (self.out / "plants" / name).write_text(diff)
                r = rules[p["rule"] - 1]
                plants.append({"rule": p["rule"], "ruleText": r["text"], "skill": r["skill"], "file": p["file"],
                               "added": added, "diff": f"plants/{name}", "note": p["note"]})
        finally:
            self.drop(wt)
        key.write_text(json.dumps({"setCommit": self.set_commit, "rules": len(rules), "rulesInSet": total,
                                   "plants": plants, "refused": refused}, indent=2) + "\n")
        self.log(f"plant: {len(plants)} plants of {len(rules)} rules, {len(refused)} refused")

    @staticmethod
    def plant_problem(wt, p, nrules, seen):
        if not 1 <= p["rule"] <= nrules:
            return f"no rule {p['rule']}"
        if p["rule"] in seen:
            return "a second plant for this rule"
        path = p["file"].replace("\\", "/").lstrip("/")
        if ".." in path or path.startswith(".claude/") or not SOURCE.search(path) or TEST.search("/" + path):
            return "not a source file (tests, .claude/ and non-code are refused)"
        f = Path(wt) / path
        if not f.is_file():
            return "no such file at the set commit"
        count = f.read_text(newline="").count(p["old"])
        if count != 1:
            return f"`old` occurs {count} times, not once"
        if p["old"] == p["new"]:
            return "`new` is the same as `old`"
        changed = max(len(p["old"].splitlines()), len(p["new"].splitlines()))
        if changed > MAX_CHANGED:
            return f"{changed} lines changed; at most {MAX_CHANGED}"
        return None

    # ---- items ------------------------------------------------------------------------------------------------------------
    def items(self):
        if (self.out / "items.json").exists():
            return self.log("items: done already")
        key = json.loads((self.out / "plant-key.json").read_text())
        found = []
        for test, ns in (("skills-test", "refs/bench/skills/A"), ("skills-test-fe", FE_NS)):
            if test == "skills-test-fe":
                git(self.sc, "fetch", "-q", str(self.fe_clone), f"+refs/bench/skills/A/*:{FE_NS}/*")
            for row in (self.tickets / test / "bases.tsv").read_text().splitlines():
                bug = row.split("\t")[0]
                patch = self.tickets / test / "A" / bug / "fix.patch"
                if not patch.exists() or patch.stat().st_size == 0:
                    self.log(f"items: {test} {bug} has no fix.patch; left out")
                    continue
                base = git(self.sc, "rev-parse", f"{ns}/{bug}").strip()
                found.append({"kind": "saved", "source": f"{test}/A/{bug}", "base": base, "diff": str(patch.relative_to(self.tickets)), "skills": True})
        for p in key["plants"]:
            found.append({"kind": "planted", "source": f"rule {p['rule']}", "rule": p["rule"], "base": self.set_commit,
                          "diff": str((self.out / p["diff"]).relative_to(self.tickets)), "skills": False})
        random.Random(SEED).shuffle(found)
        items, blind = [], {}
        for i, it in enumerate(found, 1):
            iid = f"R{i:02d}"
            items.append({"id": iid, "base": it["base"], "diff": it["diff"], "addSkills": it["skills"]})
            blind[iid] = {k: it[k] for k in ("kind", "source") } | ({"rule": it["rule"]} if "rule" in it else {})
        (self.out / "items.json").write_text(json.dumps(items, indent=2) + "\n")
        (self.out / "blind-key.json").write_text(json.dumps(blind, indent=2) + "\n")
        self.log(f"items: {sum(1 for f in found if f['kind'] == 'saved')} saved fixes, {len(key['plants'])} plants")

    # ---- review -----------------------------------------------------------------------------------------------------------
    def review(self):
        (self.out / "review").mkdir(exist_ok=True)
        for it in json.loads((self.out / "items.json").read_text()):
            dest = self.out / "review" / f"{it['id']}.json"
            if dest.exists() and json.loads(dest.read_text()).get("run") in ("checked", "not-applied"):
                continue   # an error, a failed answer or a stop is run again
            cap = self.room(REVIEW_CAP)
            diff = (self.tickets / it["diff"]).resolve()
            wt = self.worktree(it["base"])
            try:
                if it["addSkills"]:
                    git(wt, "checkout", SET_REF, "--", ".claude/skills")
                    git(wt, "commit", "-q", "-m", "bench base", env=BENCH_ENV)
                ok = git(wt, "apply", "--index", str(diff), check=False)
                if ok.returncode != 0:
                    dest.write_text(json.dumps({"run": "not-applied", "why": ok.stderr.strip()[:300]}) + "\n")
                    self.log(f"review: {it['id']} diff doesn't apply: {ok.stderr.strip()[:200]}")
                    continue
                git(wt, "commit", "-q", "-m", "bench change", env=BENCH_ENV)
                (wt / "stangent.yaml").write_text((self.sc / "stangent.yaml").read_text())
                env = {**os.environ, "STANGENT": self.stangent, "STANGENT_COST_DIR": tempfile.mkdtemp()}
                r = subprocess.run([str(REPO / "plugin/scripts/skills-review-run.sh"), "--diff", str(diff), "--max-cost", f"{cap:.4f}",
                                    "--model", MODEL, "--effort", EFFORT], cwd=wt, env=env, capture_output=True, text=True)
                fj = wt / ".stangent/skills/review/findings.json"
                rec = json.loads(fj.read_text()) if fj.exists() else {"run": "error", "exit": r.returncode, "out": (r.stdout + r.stderr)[-500:]}
                cost = transcript_cost(wt / ".stangent/skills/transcripts")
                if cost is None:   # no result line anywhere: count the whole cap, never less than was spent
                    cost = cap
                self.charge(f"review {it['id']}", float(cost))
                dest.write_text(json.dumps(rec, indent=2) + "\n")
                self.log(f"review: {it['id']} {rec.get('run')}, {len(rec.get('findings') or [])} findings, ${float(cost):.3f}")
            finally:
                self.drop(wt)

    # ---- judge ------------------------------------------------------------------------------------------------------------
    def findings(self):
        items = {i["id"]: i for i in json.loads((self.out / "items.json").read_text())}
        out = []
        for iid in sorted(items):
            p = self.out / "review" / f"{iid}.json"
            rec = json.loads(p.read_text()) if p.exists() else {}
            for k, f in enumerate(rec.get("findings") or []):
                out.append({"item": iid, "k": k, **f})
        return items, out

    def rule_text(self, item, path):
        """A rule file as the reviewer read it: learned skills from the set, anything else from the item's base."""
        for ref in ((SET_REF, item["base"]) if path.startswith(".claude/skills/") else (item["base"], SET_REF)):
            r = git(self.sc, "show", f"{ref}:{path}", check=False)
            if r.returncode == 0:
                return r.stdout
        return "(this file could not be read)"

    def judge(self):
        if (self.out / "judgments.json").exists():
            return self.log("judge: done already")
        items, fs = self.findings()
        if not fs:
            (self.out / "judgments.json").write_text(json.dumps({"verdicts": {}}) + "\n")
            return self.log("judge: no findings to judge")
        random.Random(SEED + 1).shuffle(fs)
        ids = {}
        parts = [f"# Instructions\n\n{(HERE / 'judge.md').read_text()}\n"]
        texts = {}
        for f in fs:
            texts.setdefault(f["ruleFile"], self.rule_text(items[f["item"]], f["ruleFile"]))
        parts.append("# The rule files\n\n" + "".join(f"## `{p}`\n\n````markdown\n{t.rstrip()}\n````\n\n" for p, t in sorted(texts.items())))
        by_item = {}
        for n, f in enumerate(fs, 1):
            fid = f"F{n:02d}"
            ids[fid] = f"{f['item']}#{f['k']}"
            by_item.setdefault(f["item"], []).append((fid, f))
        parts.append("# The changes and their findings\n\n")
        for c, (iid, group) in enumerate(by_item.items(), 1):
            diff = "\n".join(l for l in (self.tickets / items[iid]["diff"]).read_text().splitlines() if not l.startswith("index "))
            parts.append(f"## Change {c}\n\n```diff\n{diff.rstrip()}\n```\n\n")
            for fid, f in group:
                parts.append(f"- **{fid}** · rule (from `{f['ruleFile']}`): \"{f['rule']}\" · at `{f['at']}`: `{f['code']}` · reason: {f['why']}\n")
            parts.append("\n")
        parts.append(f"# Output schema\n\n```json\n{(HERE / 'judge.schema.json').read_text()}```\n")
        (self.out / "judge").mkdir(exist_ok=True)
        (self.out / "judge" / "input.md").write_text("".join(parts))
        td = Path(tempfile.mkdtemp())
        ans = self.call("judge", "".join(parts), (HERE / "judge.schema.json").read_text(), td, self.room(JUDGE_CAP))
        verdicts, problems = {}, []
        for v in ans["verdicts"]:
            if v["finding"] not in ids:
                problems.append(f"{v['finding']}: no such finding")
            elif ids[v["finding"]] in verdicts:
                problems.append(f"{v['finding']}: judged twice; the first kept")
            else:
                verdicts[ids[v["finding"]]] = {"verdict": v["verdict"], "why": v["why"]}
        missing = [fid for fid, key in ids.items() if key not in verdicts]
        (self.out / "judgments.json").write_text(json.dumps({"verdicts": verdicts, "unjudged": missing, "problems": problems,
                                                             "ids": ids}, indent=2) + "\n")
        self.log(f"judge: {len(verdicts)} judged, {len(missing)} unjudged")

    # ---- score ------------------------------------------------------------------------------------------------------------
    def score(self):
        key = json.loads((self.out / "plant-key.json").read_text())
        blind = json.loads((self.out / "blind-key.json").read_text())
        items, fs = self.findings()
        judged = json.loads((self.out / "judgments.json").read_text()) if (self.out / "judgments.json").exists() else None
        verdicts = (judged or {}).get("verdicts", {})
        plants = {p["rule"]: p for p in key["plants"]}
        caught, missed, hit_keys = [], [], set()
        for iid, b in blind.items():
            if b["kind"] != "planted":
                continue
            p = plants[b["rule"]]
            hit = [f for f in fs if f["item"] == iid and f["at"].rsplit(":", 1)[0] == p["file"]
                   and int(f["at"].rsplit(":", 1)[1]) in p["added"] and rule_words(f["rule"]) in squash(p["ruleText"])]
            hit_keys |= {(iid, f["k"]) for f in hit}
            (caught if hit else missed).append({"item": iid, "rule": p["rule"], "file": p["file"]})
        saved = [f for f in fs if blind[f["item"]]["kind"] == "saved"]
        unjudged = [f for f in saved if f"{f['item']}#{f['k']}" not in verdicts]
        false = [f for f in saved if verdicts.get(f"{f['item']}#{f['k']}", {}).get("verdict") is False]
        other = [f for f in fs if blind[f["item"]]["kind"] == "planted" and (f["item"], f["k"]) not in hit_keys]
        notrun = [iid for iid in blind if not (self.out / "review" / f"{iid}.json").exists()
                  or json.loads((self.out / "review" / f"{iid}.json").read_text()).get("run") not in ("checked",)]
        n_plants = len(caught) + len(missed)
        caught_rate = len(caught) / n_plants if n_plants else None
        false_rate = len(false) / len(saved) if saved else 0.0
        if n_plants == 0:
            verdict = "no-measure"
        elif notrun or unjudged or judged is None:
            verdict = "incomplete"
        else:
            verdict = "passed" if caught_rate >= BAR_CAUGHT and false_rate <= BAR_FALSE else "failed"
        out = {
            "bar": f"caught >= {BAR_CAUGHT:.0%} of planted breaks and <= {BAR_FALSE:.0%} of findings on saved fixes false (D443)",
            "verdict": verdict, "plants": n_plants, "caught": len(caught), "caughtRate": caught_rate,
            "savedItems": sum(1 for b in blind.values() if b["kind"] == "saved"), "findingsOnSaved": len(saved),
            "falseOnSaved": len(false), "falseRate": false_rate, "unjudgedOnSaved": len(unjudged),
            "findingsOnPlantedOtherRules": len(other), "itemsNotChecked": notrun, "costUsd": round(self.spent(), 4),
            "caughtList": caught, "missedList": missed,
            "falseList": [{"item": f["item"], "at": f["at"], "rule": f["rule"], "judge": verdicts[f"{f['item']}#{f['k']}"]["why"]} for f in false],
        }
        (self.out / "score.json").write_text(json.dumps(out, indent=2) + "\n")
        pct = lambda x: "n/a" if x is None else f"{x:.0%}"
        md = [f"# D443: does the standards check catch rule breaks?\n",
              f"**Bar** (frozen before the run): {out['bar']}. **Verdict: {verdict}.**\n",
              "| | |", "|---|---|",
              f"| Planted breaks caught | {len(caught)} of {n_plants} ({pct(caught_rate)}) |",
              f"| Findings on the {out['savedItems']} saved fixes | {len(saved)}, false {len(false)} ({pct(false_rate if saved else None)}) |",
              f"| Findings on planted changes naming other rules | {len(other)} (reported, not scored) |",
              f"| Items not checked | {len(notrun)} |", f"| Cost | ${self.spent():.2f} |", ""]
        if missed:
            md += ["Missed plants: " + ", ".join(f"rule {m['rule']} ({m['item']})" for m in missed), ""]
        (self.out / "score.md").write_text("\n".join(md) + "\n")
        print(json.dumps({k: out[k] for k in ("verdict", "caught", "plants", "findingsOnSaved", "falseOnSaved", "costUsd")}))


def rule_words(quote):
    """A finding's rule quote without a leading list number ("3. Controllers…" → "Controllers…")."""
    return re.sub(r"^\d+\.\s+", "", squash(quote))


def transcript_cost(folder):
    """The cost of every result line in the review driver's transcripts, or None when there is none."""
    total, seen = 0.0, False
    for t in sorted(Path(folder).glob("review-*.jsonl")) if Path(folder).exists() else []:
        for line in t.read_text().splitlines():
            try:
                o = json.loads(line)
            except json.JSONDecodeError:
                continue
            if isinstance(o, dict) and o.get("type") == "result":
                total += float(o.get("total_cost_usd") or 0); seen = True
    return total if seen else None


def added_lines(diff, path):
    """(new line number, text) of each line the diff adds to <path>."""
    out, cur, n, hunk = [], None, 0, False
    for line in diff.splitlines():
        if line.startswith("diff --git "):
            cur, hunk = None, False
            continue
        if not hunk and line.startswith("+++ "):
            cur = line[4:].removeprefix("b/")
            continue
        m = re.match(r"^@@ -\d+(?:,\d+)? \+(\d+)(?:,\d+)? @@", line)
        if m:
            n, hunk = int(m.group(1)), True
            continue
        if not hunk or cur != path or not line:
            continue
        if line[0] == "+":
            out.append((n, line[1:])); n += 1
        elif line[0] == " ":
            n += 1
    return out


def main(argv):
    pos, max_cost, fe = [], None, None
    i = 0
    while i < len(argv):
        a = argv[i]
        if a == "--max-cost":
            max_cost = float(argv[i + 1]); i += 2
        elif a == "--fe-clone":
            fe = argv[i + 1]; i += 2
        elif a.startswith("-"):
            die(__doc__.split("usage: ")[1].split("\n")[0])
        else:
            pos.append(a); i += 1
    if len(pos) < 3:
        die("usage: " + __doc__.split("usage: ")[1].split("\n")[0])
    run = Run(pos[0], pos[1], max_cost, fe)
    for phase in pos[2:]:
        if phase not in ("plant", "items", "review", "judge", "score"):
            die(f"no phase {phase}")
        getattr(run, phase)()


if __name__ == "__main__":
    main(sys.argv[1:])
