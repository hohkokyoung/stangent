#!/usr/bin/env python3
"""Bar 3 (D544, D558): the PR review's AI standards check on real Sonarr PRs with two packs pinned, test-only.

Frozen in bar3.md (SHA-256 in D558) before any paid run. Phases, in order; each skips what is done:
  setup   free: the bench worktree (Sonarr at 0bffefe7c8, the code graph linked in, stangent.yaml), the two packs copied by
          `stangent skills add` into <out>/packs/.
  pick    free: the 10 PRs, by bar3.md's rule.
  build   free: per PR, base = parent + packs, pr = the PR cherry-picked onto it (refs/bench/pr3/<id>/{base,pr}).
  plant   paid: one planter call per PR; code checks each edit (rule quoted from a pack, a non-test source file the PR changes,
          `old` once, at most MAX_CHANGED lines, adds a line); the rest applied as one commit (refs/bench/pr3/<id>/head).
  review  paid: per PR, plugin/scripts/pr-review-run.sh --base base --head head --max-cost REVIEW_CAP; its run kept.
  judge   paid: one blind judge call (or a few) on every kept finding.
  score   free: the bar.

usage: bar3.py <phase>... [--max-cost USD] [--out FOLDER]
env:   STANGENT (default: dotnet <this repo>/src/Stangent.Cli/bin/Debug/net10.0/stangent.dll), CLAUDE (default: claude),
       BENCH (default: ~/Projects/stangent-bench/sonarr-pr3), CLONE (default: ~/Projects/stangent-bench/sonarr)
"""
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
TIP = "0bffefe7c8"
PACKS = ["dotnet-webapi", "react-best-practices"]
MODEL, EFFORT = "claude-sonnet-5-5", "medium"
COUNT, BIG = 10, 60_000
MAX_DIFF = 150_000
MAX_CHANGED = 15
PLANTER_CAP, REVIEW_CAP, JUDGE_CAP = 0.25, 0.60, 0.50
JUDGE_BATCH = 40
CONTEXT = 15
# The bar (D544), frozen in bar3.md before any paid run.
BAR_CAUGHT, BAR_FALSE = 0.80, 0.10
API = re.compile(r"^src/Sonarr\.(Api\.V3|Api\.V5|Http)/")
FRONT = re.compile(r"^frontend/src/")
SOURCE = re.compile(r"\.(cs|ts|tsx|js|jsx)$")
TEST = re.compile(r"/(tests?|specs?|__tests__|e2e)/|\.(tests?|specs?|integrationtests?|unittests?)/|[./](test|spec)s?\.[a-z]+$|Tests?\.cs$|Fixture\.cs$", re.I)
BENCH_ENV = {"GIT_AUTHOR_NAME": "bench", "GIT_AUTHOR_EMAIL": "bench@localhost", "GIT_COMMITTER_NAME": "bench",
             "GIT_COMMITTER_EMAIL": "bench@localhost", "GIT_AUTHOR_DATE": "2026-01-01T00:00:00Z", "GIT_COMMITTER_DATE": "2026-01-01T00:00:00Z"}
YAML = f"""version: 1
ai:
  enabled: true
  steps:
    stangent-skill-reviewer:
      model: {MODEL}
      effort: {EFFORT}
"""


def die(msg, code=2):
    print(f"bar3: {msg}", file=sys.stderr)
    sys.exit(code)


def git(cwd, *args, check=True, env=None, inp=None):
    r = subprocess.run(["git", *args], cwd=cwd, capture_output=True, text=True, input=inp, env={**os.environ, **(env or {})})
    if check and r.returncode != 0:
        die(f"git {' '.join(args)} failed in {cwd}: {r.stderr.strip()[:300]}", 1)
    return r.stdout if check else r


def squash(s):
    return re.sub(r"\s+", " ", s.replace("`", "").replace("*", "")).strip()


def units(text):
    """A rule file's rule units: paragraphs between blank lines; inside one, each list item or table row its own unit."""
    out = []
    for para in re.split(r"\n\s*\n", text.replace("\r\n", "\n")):
        lines = para.split("\n")
        if any(re.match(r"^\s*([-*|]|\d+\.)\s", l) for l in lines):
            cur = []
            for l in lines:
                if re.match(r"^\s*([-*|]|\d+\.)\s", l) and cur:
                    out.append(" ".join(cur))
                    cur = []
                cur.append(l)
            if cur:
                out.append(" ".join(cur))
        else:
            out.append(" ".join(lines))
    return [squash(u) for u in out if squash(u)]


def unit_of(text, quote):
    """The rule units a quote touches, by position in the squashed file (a quote may run across two)."""
    flat = squash(text)
    q = squash(quote)
    at = flat.find(q)
    if at < 0 or not q:
        return set()
    hit, pos = set(), 0
    for i, u in enumerate(units(text)):
        start = flat.find(u, pos)
        if start < 0:
            continue
        end = start + len(u)
        pos = end
        if start < at + len(q) and at < end:
            hit.add(i)
    return hit


def added_lines(diff):
    """{path: [new-side line numbers the diff adds]}."""
    out, path, n = {}, None, 0
    for line in diff.split("\n"):
        if line.startswith("+++ "):
            p = line[4:].strip()
            path = None if p == "/dev/null" else (p[2:] if p.startswith("b/") else p)
            continue
        m = re.match(r"^@@ -\d+(?:,\d+)? \+(\d+)(?:,\d+)? @@", line)
        if m:
            n = int(m.group(1))
            continue
        if path is None or line.startswith("diff --git") or line.startswith("--- "):
            continue
        if line.startswith("+"):
            out.setdefault(path, []).append(n)
            n += 1
        elif line.startswith(" ") or line == "":
            n += 1
    return out


REFUSED = re.compile(r"disabled Claude subscription|API key|usage limit|limit reached|rate.?limit|out of( extra)? usage|quota|not logged in|log ?in", re.I)


def ledger(cost_dir):
    """The driver's spend, from cost-guard.sh's `spent` file (one dollar figure a call)."""
    p = Path(cost_dir) / "spent"
    if not p.exists():
        return 0.0
    return sum(float(l) for l in p.read_text().split() if re.match(r"^[0-9.]+$", l))


class Run:
    def __init__(self, out, max_cost):
        self.clone = Path(os.environ.get("CLONE", Path.home() / "Projects" / "stangent-bench" / "sonarr")).resolve()
        self.bench = Path(os.environ.get("BENCH", Path.home() / "Projects" / "stangent-bench" / "sonarr-pr3"))
        self.out = Path(out).resolve()
        self.packs = self.bench.parent / (self.bench.name + "-packs")   # third-party copies stay out of stangent's repo
        self.out.mkdir(parents=True, exist_ok=True)
        self.max_cost = max_cost
        dll = REPO / "src/Stangent.Cli/bin/Debug/net10.0/stangent.dll"
        self.stangent = os.environ.get("STANGENT", f"dotnet {dll}")
        self.claude = os.environ.get("CLAUDE", "claude")

    # ---- money --------------------------------------------------------------------------------------------------------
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
            self.charge(what, budget)
            self.log(f"{what}: claude gave no JSON (exit {r.returncode}): {r.stderr[:300]}")
            return None
        self.charge(what, float(res.get("total_cost_usd") or 0))
        if res.get("is_error") and REFUSED.search(str(res.get("result"))):
            # Claude Code refused the call (account, plan or limit): every later call would be refused too (attempt 1).
            self.log(f"{what}: refused by Claude Code: {str(res.get('result'))[:300]}")
            die("stopped: Claude Code refuses calls on this account; fix the sign-in, then run the same command again", 5)
        if res.get("is_error") or not isinstance(res.get("structured_output"), dict):
            self.log(f"{what}: no structured answer ({res.get('subtype')}): {str(res.get('result'))[:300]}")
            return None
        return res["structured_output"]

    def worktree(self, commit):
        d = Path(tempfile.mkdtemp()) / "wt"
        git(self.bench, "worktree", "add", "--detach", "-q", str(d), commit)
        return d

    def drop(self, wt):
        git(self.bench, "worktree", "remove", "--force", str(wt), check=False)

    def ref(self, pid, name):
        return f"refs/bench/pr3/{pid}/{name}"

    def prs(self):
        return json.loads((self.out / "prs.json").read_text())["prs"]

    # ---- setup --------------------------------------------------------------------------------------------------------
    def setup(self):
        if not self.bench.exists():
            git(self.clone, "worktree", "add", "--detach", "-q", str(self.bench), TIP)
        st = self.bench / ".stangent"
        st.mkdir(exist_ok=True)
        graph = st / "graph.sqlite"
        if not graph.exists():
            graph.symlink_to(Path.home() / "Projects" / "stangent-bench" / "sonarr-fill" / ".stangent" / "graph.sqlite")
        cache = st / "skills" / "cache"
        if not cache.exists():
            shutil.copytree(Path.home() / "Projects" / "stangent-bench" / "sonarr-skills" / ".stangent" / "skills" / "cache", cache)
        (self.bench / "stangent.yaml").write_text(YAML)
        exclude = Path(git(self.bench, "rev-parse", "--git-path", "info/exclude").strip())
        if not exclude.is_absolute():
            exclude = self.bench / exclude
        text = exclude.read_text() if exclude.exists() else ""
        for line in (".stangent/", "stangent.yaml"):
            if line not in text.split("\n"):
                text += ("" if text.endswith("\n") or not text else "\n") + line + "\n"
        exclude.write_text(text)
        packs = self.packs
        if not packs.exists():
            git(self.bench, "checkout", "-q", "--detach", TIP)
            for p in PACKS:
                r = subprocess.run([*self.stangent.split(), "skills", "add", p], cwd=self.bench, capture_output=True, text=True)
                if r.returncode != 0:
                    die(f"skills add {p}: {r.stdout[-300:]} {r.stderr[-300:]}", 1)
            shutil.copytree(self.bench / ".claude" / "skills", packs / ".claude" / "skills")
            shutil.rmtree(self.bench / ".claude" / "skills")
        import hashlib
        files = {f.relative_to(packs).as_posix(): hashlib.sha256(f.read_bytes()).hexdigest()[:16] for f in sorted(packs.rglob("*")) if f.is_file()}
        (self.out / "packs.json").write_text(json.dumps({"packs": PACKS, "where": str(packs), "files": files}, indent=2) + "\n")
        self.log(f"setup: {self.bench} at {TIP}, packs {', '.join(PACKS)} in {packs}")

    # ---- pick ---------------------------------------------------------------------------------------------------------
    def pick(self):
        if (self.out / "prs.json").exists():
            return self.log("pick: done already")
        cands = []
        for c in git(self.bench, "rev-list", "--first-parent", "--no-merges", TIP, "--max-count", "400").split():
            subject = git(self.bench, "log", "-1", "--format=%s", c).strip()
            if "Weblate" in subject or "translation" in subject.lower():
                continue
            files = [f for f in git(self.bench, "diff", "--name-only", f"{c}^", c).split()]
            src = [f for f in files if SOURCE.search(f) and not TEST.search("/" + f) and (API.search(f) or FRONT.search(f))]
            if not src:
                continue
            diff = git(self.bench, "diff", "--no-color", f"{c}^", c)
            if len(diff) > MAX_DIFF or not added_lines(diff):
                continue
            cands.append({"commit": c, "subject": subject, "chars": len(diff), "api": any(API.search(f) for f in src),
                          "front": any(FRONT.search(f) for f in src), "date": git(self.bench, "log", "-1", "--format=%cs", c).strip()})
            small = [x for x in cands if x["chars"] <= BIG]
            if len(small) >= COUNT * 3 and any(x["chars"] > BIG for x in cands):
                break
        small = [x for x in cands if x["chars"] <= BIG]
        big = [x for x in cands if x["chars"] > BIG][:1]
        if not big:
            die("no PR over 60,000 characters in the window")
        chosen, rest = small[:COUNT - 1], small[COUNT - 1:]
        for kind in ("api", "front"):
            while sum(1 for x in chosen + big if x[kind]) < 3:
                nxt = next((x for x in rest if x[kind]), None)
                if nxt is None:
                    die(f"not enough PRs touching {kind}")
                rest.remove(nxt)
                # The oldest of the chosen that isn't needed for the other kind goes.
                other = "front" if kind == "api" else "api"
                drop = next(x for x in reversed(chosen) if not x[kind] and (not x[other] or sum(1 for y in chosen + big if y[other]) > 3))
                chosen.remove(drop)
                chosen.append(nxt)
        prs = [dict(x, id=f"P{i:02d}") for i, x in enumerate(sorted(chosen + big, key=lambda x: x["date"], reverse=True), 1)]
        (self.out / "prs.json").write_text(json.dumps({"tip": TIP, "prs": prs}, indent=2) + "\n")
        self.log(f"pick: {len(prs)} PRs, {sum(1 for p in prs if p['api'])} touch the API, {sum(1 for p in prs if p['front'])} the frontend, "
                 f"{sum(1 for p in prs if p['chars'] > BIG)} over {BIG} characters")

    # ---- build --------------------------------------------------------------------------------------------------------
    def build(self):
        for p in self.prs():
            if git(self.bench, "rev-parse", "-q", "--verify", self.ref(p["id"], "pr"), check=False).returncode == 0:
                continue
            wt = self.worktree(f"{p['commit']}^")
            try:
                shutil.copytree(self.packs / ".claude", wt / ".claude", dirs_exist_ok=True)
                git(wt, "add", "-A", ".claude")
                git(wt, "commit", "-q", "-m", "Pin the dotnet-webapi and react-best-practices packs", env=BENCH_ENV)
                base = git(wt, "rev-parse", "HEAD").strip()
                git(wt, "cherry-pick", "--allow-empty", "-x", p["commit"], env=BENCH_ENV)
                pr = git(wt, "rev-parse", "HEAD").strip()
            finally:
                self.drop(wt)
            git(self.bench, "update-ref", self.ref(p["id"], "base"), base)
            git(self.bench, "update-ref", self.ref(p["id"], "pr"), pr)
        self.log("build: bases and PRs made")

    # ---- plant --------------------------------------------------------------------------------------------------------
    def rule_files(self):
        return {f"{d.parent.relative_to(self.packs).as_posix()}/SKILL.md": d.read_text()
                for d in sorted((self.packs / ".claude" / "skills").glob("*/SKILL.md"))}

    def rule_text(self, pid, path):
        """A rule file as committed at the PR's base: the packs, or the repo's own (Sonarr's AGENTS.md)."""
        r = git(self.bench, "show", f"{self.ref(pid, 'base')}:{path}", check=False)
        return r.stdout if r.returncode == 0 else "(not found)"

    def plant(self):
        key = self.out / "plant-key.json"
        done = json.loads(key.read_text()) if key.exists() else {"plants": [], "refused": [], "planted": []}
        rules = self.rule_files()
        listing = "".join(f"## `{path}`\n\n````markdown\n{text.rstrip()}\n````\n\n" for path, text in rules.items())
        for p in self.prs():
            if p["id"] in done["planted"]:
                continue
            pr = git(self.bench, "rev-parse", self.ref(p["id"], "pr")).strip()
            base = git(self.bench, "rev-parse", self.ref(p["id"], "base")).strip()
            changed = [f for f in git(self.bench, "diff", "--name-only", "--diff-filter=AM", base, pr).split()
                       if SOURCE.search(f) and not TEST.search("/" + f) and not f.startswith(".claude/")]
            prompt = (f"# Instructions\n\n{(HERE / 'planter.md').read_text()}\n# The rule files\n\n{listing}"
                      f"# The files this PR changes\n\n" + "".join(f"- `{f}`\n" for f in changed) +
                      f"\n# Output schema\n\n```json\n{(HERE / 'planter.schema.json').read_text()}```\n")
            wt = self.worktree(pr)
            try:
                ans = self.call(f"plant-{p['id']}", prompt, (HERE / "planter.schema.json").read_text(), wt, self.room(PLANTER_CAP), "Read,Grep,Glob", 30)
                accepted = []
                for e in (ans or {}).get("plants", [])[:2]:
                    e["file"] = e["file"].replace("\\", "/").lstrip("/")
                    why = self.plant_problem(wt, e, rules, changed, accepted)
                    if why:
                        done["refused"].append({"pr": p["id"], "file": e["file"], "rule": e["rule"], "why": why})
                        continue
                    f = wt / e["file"]
                    text = f.read_text(newline="")
                    e["_start"] = text.find(e["old"])   # where the edit lands, with earlier edits to the file already in
                    f.write_text(text.replace(e["old"], e["new"], 1), newline="")
                    accepted.append(e)
                if accepted:
                    git(wt, "add", "-A")
                    git(wt, "commit", "-q", "-m", "Tidy up", env=BENCH_ENV)
                head = git(wt, "rev-parse", "HEAD").strip()
                diff = git(wt, "diff", "--no-color", pr, head)
                lines = added_lines(diff)
                for i, e in enumerate(accepted, 1):
                    # Each plant's own added lines: the lines its `new` text spans in the head, that the diff adds.
                    own = sorted(set(self.span(wt, e, accepted)) & set(lines.get(e["file"], [])))
                    if not own:
                        done["refused"].append({"pr": p["id"], "file": e["file"], "rule": e["rule"], "why": "the edit adds no line"})
                        continue
                    done["plants"].append({"pr": p["id"], "plant": f"{p['id']}-{i}", "file": e["file"], "rule": e["rule"], "ruleFile": e["ruleFile"],
                                           "added": own, "note": e["note"]})
                git(self.bench, "update-ref", self.ref(p["id"], "head"), head)
            finally:
                self.drop(wt)
            done["planted"].append(p["id"])
            key.write_text(json.dumps(done, indent=2) + "\n")
        self.log(f"plant: {len(done['plants'])} plants in {len(done['planted'])} PRs, {len(done['refused'])} refused")

    @staticmethod
    def plant_problem(wt, e, rules, changed, accepted):
        rf = e["ruleFile"].replace("\\", "/").lstrip("/")
        if rf not in rules:
            return f"no rule file {rf}"
        if len(squash(e["rule"])) < 20 or squash(e["rule"]) not in squash(rules[rf]):
            return "the rule isn't quoted word for word from that rule file"
        e["ruleFile"] = rf
        if e["file"] not in changed:
            return "not a non-test source file the PR changes"
        if len(set(changed)) >= 2 and any(a["file"] == e["file"] for a in accepted):
            return "the second plant is in the same file though the PR changes two or more"
        f = Path(wt) / e["file"]
        text = f.read_text(newline="")
        for a in accepted:
            if a["file"] == e["file"]:
                text = text.replace(a["old"], a["new"], 1)
        if text.count(e["old"]) != 1:
            return f"`old` occurs {text.count(e['old'])} times, not once"
        if e["old"] == e["new"]:
            return "`new` is the same as `old`"
        if max(len(e["old"].splitlines()), len(e["new"].splitlines())) > MAX_CHANGED:
            return f"more than {MAX_CHANGED} lines changed"
        return None

    @staticmethod
    def span(wt, e, accepted):
        """The head's lines an edit's `new` text covers: from where it was applied, moved by later edits to the same file
        that landed above it (fresh check, D557: the first match of `new` could be another place)."""
        start = e["_start"]
        for a in accepted[accepted.index(e) + 1:]:
            if a["file"] == e["file"] and a["_start"] < start:
                start += len(a["new"]) - len(a["old"])
        head_text = (Path(wt) / e["file"]).read_text(newline="")
        first = head_text[:start].count("\n") + 1
        count = e["new"].count("\n") + (0 if e["new"].endswith("\n") or not e["new"] else 1)
        return list(range(first, first + count))

    # ---- review -------------------------------------------------------------------------------------------------------
    def review(self):
        (self.out / "review").mkdir(exist_ok=True)
        for p in self.prs():
            dest = self.out / "review" / f"{p['id']}.json"
            if dest.exists():
                continue
            cap = self.room(REVIEW_CAP)
            base = git(self.bench, "rev-parse", self.ref(p["id"], "base")).strip()
            head = git(self.bench, "rev-parse", self.ref(p["id"], "head")).strip()
            git(self.bench, "checkout", "-q", "--detach", base)
            env = {**os.environ, "STANGENT": self.stangent, "STANGENT_COST_DIR": tempfile.mkdtemp(), "STANGENT_MAX_COST": ""}
            r = subprocess.run([str(REPO / "plugin/scripts/pr-review-run.sh"), "--base", base, "--head", head, "--max-cost", f"{cap:.4f}"],
                               cwd=self.bench, env=env, capture_output=True, text=True)
            (self.out / "review" / f"{p['id']}.log").write_text(r.stderr)
            run = self.bench / ".stangent" / "pr" / "standards"
            keep = self.out / "review" / p["id"]
            if keep.exists():
                shutil.rmtree(keep)
            if run.exists():
                shutil.copytree(run, keep, ignore=shutil.ignore_patterns("change.diff", "input.md"))
            try:
                env_out = json.loads(r.stdout)
                std = env_out["result"]["standards"]
            except (json.JSONDecodeError, KeyError, TypeError):
                spent_file = Path(env["STANGENT_COST_DIR"]) / "spent"
                # The driver's guard writes every call's cost; only with no record at all is the whole cap counted.
                self.charge(f"review {p['id']}", ledger(env["STANGENT_COST_DIR"]) if spent_file.exists() else cap)
                if REFUSED.search(r.stderr):
                    dest.unlink(missing_ok=True)
                    die(f"stopped at {p['id']}: Claude Code refuses calls on this account; fix the sign-in, then run the same command again", 5)
                dest.write_text(json.dumps({"error": True, "exit": r.returncode, "out": r.stdout[-800:], "err": r.stderr[-800:]}, indent=2) + "\n")
                self.log(f"review: {p['id']} gave no review (exit {r.returncode}); its measured cost counted")
                continue
            # What the driver's own guard measured, call by call; never less than the run's own figure (fresh check, D557).
            self.charge(f"review {p['id']}", max(float(std.get("costUsd") or 0), ledger(env["STANGENT_COST_DIR"])))
            dest.write_text(json.dumps({"exit": r.returncode, "standards": std,
                                        "lineComments": [c for c in env_out["result"]["lineComments"] if c["kind"] == "standards"]}, indent=2) + "\n")
            self.log(f"review: {p['id']} {std.get('findings')} findings, ${std.get('costUsd')}, {std.get('parts')} part(s)")
        git(self.bench, "checkout", "-q", "--detach", TIP)

    def findings(self):
        out = []
        for p in self.prs():
            keep = self.out / "review" / p["id"]
            for part in sorted(keep.glob("part-*/findings.json")) if keep.exists() else []:
                for k, f in enumerate(json.loads(part.read_text())["findings"]):
                    out.append(dict(f, pr=p["id"], id=f"F{len(out) + 1}"))
        return out

    # ---- judge --------------------------------------------------------------------------------------------------------
    def judge(self):
        dest = self.out / "judgments.json"
        if dest.exists():
            return self.log("judge: done already")
        fs = self.findings()
        verdicts, problems = {}, []
        (self.out / "judge").mkdir(exist_ok=True)
        for b in range(0, len(fs), JUDGE_BATCH):
            batch = fs[b:b + JUDGE_BATCH]
            used = sorted({f["ruleFile"] for f in batch})
            parts = [f"# Instructions\n\n{(HERE / 'judge.md').read_text()}\n# The rule files\n\n"]
            for rf in used:
                # Every PR's base holds the same packs and AGENTS.md (unchanged across the window); the first PR's copy stands.
                pid = next(f["pr"] for f in batch if f["ruleFile"] == rf)
                parts.append(f"## `{rf}`\n\n````markdown\n{self.rule_text(pid, rf).rstrip()}\n````\n\n")
            parts.append("# The findings\n\n")
            for f in batch:
                head = git(self.bench, "rev-parse", self.ref(f["pr"], "head")).strip()
                path, line = f["at"].rsplit(":", 1)
                text = git(self.bench, "show", f"{head}:{path}").split("\n")
                n = int(line)
                ctx = "\n".join(f"{'>>' if i == n else '  '} {i:5}  {text[i - 1]}" for i in range(max(1, n - CONTEXT), min(len(text), n + CONTEXT) + 1))
                parts.append(f"## {f['id']}\n\n- rule file: `{f['ruleFile']}`\n- rule: {f['rule']}\n- at: `{f['at']}`\n- reason: {f['why']}\n\n```\n{ctx}\n```\n\n")
            parts.append(f"# Output schema\n\n```json\n{(HERE / 'judge.schema.json').read_text()}```\n")
            prompt = "".join(parts)
            (self.out / "judge" / f"input-{b // JUDGE_BATCH + 1}.md").write_text(prompt)
            td = tempfile.mkdtemp()
            ans = self.call(f"judge-{b // JUDGE_BATCH + 1}", prompt, (HERE / "judge.schema.json").read_text(), td, self.room(JUDGE_CAP))
            for v in (ans or {}).get("verdicts", []):
                if v["finding"] in verdicts:
                    problems.append(f"{v['finding']}: judged twice; the first kept")
                    continue
                verdicts[v["finding"]] = {"verdict": v["verdict"], "why": v["why"]}
        missing = [f["id"] for f in fs if f["id"] not in verdicts]
        dest.write_text(json.dumps({"verdicts": verdicts, "unjudged": missing, "problems": problems}, indent=2) + "\n")
        self.log(f"judge: {len(verdicts)} judged, {len(missing)} unjudged")

    # ---- score --------------------------------------------------------------------------------------------------------
    def score(self):
        key = json.loads((self.out / "plant-key.json").read_text())
        fs = self.findings()
        judged = json.loads((self.out / "judgments.json").read_text()) if (self.out / "judgments.json").exists() else {"verdicts": {}, "unjudged": [f["id"] for f in fs]}
        v = judged["verdicts"]
        plants = key["plants"]
        planted_lines = {(p["pr"], p["file"], n) for p in plants for n in p["added"]}
        caught = []
        for p in plants:
            want = unit_of(self.rule_text(p["pr"], p["ruleFile"]), p["rule"])
            hit = [f for f in fs if f["pr"] == p["pr"] and f["at"].rsplit(":", 1)[0] == p["file"]
                   and int(f["at"].rsplit(":", 1)[1]) in p["added"] and f["ruleFile"] == p["ruleFile"] and unit_of(self.rule_text(f["pr"], f["ruleFile"]), f["rule"]) & want]
            caught.append({"plant": p["plant"], "caught": bool(hit), "by": [f["id"] for f in hit]})
        n_caught = sum(1 for c in caught if c["caught"])
        false = [f for f in fs if f["id"] in v and v[f["id"]]["verdict"] is False]
        unjudged = [f for f in fs if f["id"] not in v]
        real = [f for f in fs if (f["pr"], f["at"].rsplit(":", 1)[0], int(f["at"].rsplit(":", 1)[1])) not in planted_lines]
        caught_rate = n_caught / len(plants) if plants else 0.0
        false_rate = len(false) / len(fs) if fs else 0.0
        reviews = {p["id"]: json.loads((self.out / "review" / f"{p['id']}.json").read_text()) for p in self.prs() if (self.out / "review" / f"{p['id']}.json").exists()}
        if not fs:
            verdict = "failed (no kept finding)"
        elif unjudged or len(reviews) < len(self.prs()):
            verdict = "incomplete"
        else:
            verdict = "passed" if caught_rate >= BAR_CAUGHT and false_rate <= BAR_FALSE else "failed"
        score = {
            "plants": len(plants), "caught": n_caught, "caughtRate": round(caught_rate, 4), "findings": len(fs), "false": len(false),
            "falseRate": round(false_rate, 4), "unjudged": len(unjudged), "verdict": verdict, "costUsd": round(self.spent(), 4),
            "realLineFindings": len(real), "realLineTrue": sum(1 for f in real if v.get(f["id"], {}).get("verdict") is True),
            "perPr": {pid: {"findings": sum(1 for f in fs if f["pr"] == pid), "onRealLines": sum(1 for f in real if f["pr"] == pid),
                            "parts": r["standards"].get("parts"), "notChecked": len(r["standards"].get("notChecked") or []),
                            "costUsd": r["standards"].get("costUsd")} for pid, r in reviews.items()},
            "caughtList": caught, "falseList": [{"id": f["id"], "pr": f["pr"], "at": f["at"], "rule": f["rule"], "judge": v[f["id"]]["why"]} for f in false],
            "refusedPlants": key["refused"],
        }
        (self.out / "score.json").write_text(json.dumps(score, indent=2) + "\n")
        md = [f"# Bar 3 (D558): {verdict}\n",
              "| | |", "|---|---|",
              f"| Plants caught | {n_caught} of {len(plants)} ({caught_rate:.0%}; bar ≥ 80%) |",
              f"| Kept findings judged false | {len(false)} of {len(fs)} ({false_rate:.0%}; bar ≤ 10%) |",
              f"| Unjudged | {len(unjudged)} |",
              f"| Findings on real (unplanted) lines | {len(real)}, judged true {score['realLineTrue']} |",
              f"| Plants refused by code | {len(key['refused'])} |",
              f"| Cost | ${self.spent():.2f} |", "",
              "| PR | findings | on real lines | parts | files not checked | cost |", "|---|---|---|---|---|---|"]
        md += [f"| {pid} | {s['findings']} | {s['onRealLines']} | {s['parts']} | {s['notChecked']} | ${s['costUsd']} |" for pid, s in score["perPr"].items()]
        md += ["", "## Missed plants", ""] + [f"- {c['plant']}" for c in caught if not c["caught"]]
        md += ["", "## Judged false", ""] + [f"- {f['id']} {f['pr']} `{f['at']}`: \"{f['rule'][:120]}\" — {f['judge']}" for f in score["falseList"]]
        (self.out / "score.md").write_text("\n".join(md) + "\n")
        self.log(f"score: {verdict}: caught {n_caught}/{len(plants)}, false {len(false)}/{len(fs)}, ${self.spent():.2f}")


def main(argv):
    phases, max_cost, out = [], None, str(REPO / "benchmark/results/2026-11-30-pr-standards")
    i = 0
    while i < len(argv):
        a = argv[i]
        if a == "--max-cost":
            max_cost = float(argv[i + 1]); i += 2
        elif a == "--out":
            out = argv[i + 1]; i += 2
        else:
            phases.append(a); i += 1
    known = ["setup", "pick", "build", "plant", "review", "judge", "score"]
    if not phases or any(p not in known for p in phases):
        die(__doc__)
    run = Run(out, max_cost)
    for p in known:
        if p in phases:
            getattr(run, p)()


if __name__ == "__main__":
    main(sys.argv[1:])
