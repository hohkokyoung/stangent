#!/usr/bin/env python3
"""Phase 7b bar 1b (D630, D632): pick pairs of real Sonarr commits, B later than A on the same code.

Committed before the run. Reads git only; changes nothing. Deterministic: the same clone gives the same list.

  pick_pairs.py --repo ~/Projects/stangent-bench/sonarr > pairs.json

A commit is eligible when it is a non-merge commit in RANGE changing at most 20 files and 800 lines, at least one of them a
C# file under src/ that isn't a test. (Other files may change too; the truth builds and tests the C# only.) Two lists, so the run isn't all of one kind:

- "uses": B's added lines name a type or member A declared that the code didn't have before A (no whole-word match under
  src/ at A's parent). A is the nearest earlier eligible commit (at most 400 back) that B uses so.
- "same file": A is the nearest earlier eligible commit (at most 400 back) changing one of B's non-test files, and B uses
  nothing A declared.

A pair is kept when B's patch applies cleanly both on A (the source, `dev` = A then B) and on A's parent (the target,
`uat`): a conflict is layer 2's to find (D614), so bar 1b measures what builds. No commit is used in two pairs. Each list
is ranked newest B first and holds up to 12 candidates; the run (run_pairs.py) takes the first 5 of each that build with A,
so 10 pairs.
"""
import argparse
import json
import os
import re
import subprocess
import sys
import tempfile

# From Sonarr's move to .NET 8 (6b92627004, "New: Bump to .NET 8") to develop's tip as cloned for the benchmark. Only .NET 10's
# SDK is installed: a .NET 8 tree is built by it (global.json replaced), and a pair that doesn't build with A is skipped by
# the run, so a tool problem never counts as a dependency.
RANGE = "6b92627004..465b5192ac"
PER_LIST = 12
BACK = 400
WORD = re.compile(r"\b[A-Za-z_][A-Za-z0-9_]*\b")
# A name a C# line declares: a type, or a member after its modifiers and type (`public bool IsValid(`, `string Name {`).
TYPE_DECL = re.compile(r"\b(?:class|interface|enum|record|struct)\s+([A-Za-z_][A-Za-z0-9_]*)")
MEMBER_DECL = re.compile(r"^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|private|protected|internal|static|virtual|override|abstract|sealed|"
                         r"async|readonly|new|partial|const|extern)\s+)+[A-Za-z_][\w<>\[\],.?]*(?:\s*<[^>]*>)?\s+([A-Za-z_][A-Za-z0-9_]*)\s*[({=;<]")


def git(repo, *args, env=None, check=True):
    p = subprocess.run(["git", "-C", repo, "-c", "core.quotePath=false", *args], capture_output=True, text=True, env=env)
    if check and p.returncode != 0:
        sys.exit(f"git {' '.join(args)}: {p.stderr}")
    return p


def is_test(path):
    return any(part.endswith(".Test") or part.endswith(".Tests") for part in path.split("/"))


def commits(repo):
    out = git(repo, "log", "--reverse", "--no-merges", "--no-renames", "--numstat", "--format=@%H%x1f%s", RANGE).stdout
    result, cur = [], None
    for line in out.splitlines():
        if line.startswith("@"):
            sha, subject = line[1:].split("\x1f", 1)
            cur = {"sha": sha, "subject": subject, "files": [], "lines": 0}
            result.append(cur)
        elif line.strip() and cur is not None:
            added, removed, path = line.split("\t", 2)
            cur["files"].append(path)
            cur["lines"] += (int(added) if added.isdigit() else 0) + (int(removed) if removed.isdigit() else 0)
    return result


def eligible(c):
    files = c["files"]
    return (1 <= len(files) <= 20 and c["lines"] <= 800
            and any(f.startswith("src/") and f.endswith(".cs") and not is_test(f) for f in files))


def applies(repo, patch, tree):
    with tempfile.TemporaryDirectory() as d:
        env = dict(os.environ, GIT_INDEX_FILE=os.path.join(d, "index"))
        git(repo, "read-tree", tree, env=env)
        p = subprocess.run(["git", "-C", repo, "apply", "--cached", "--check", "-"], input=patch, capture_output=True, text=True, env=env)
        return p.returncode == 0


def lines(repo, sha):
    diff = git(repo, "show", "--no-color", "--format=", "-U0", sha).stdout
    added = [l[1:] for l in diff.splitlines() if l.startswith("+") and not l.startswith("+++")]
    removed = [l[1:] for l in diff.splitlines() if l.startswith("-") and not l.startswith("---")]
    return added, removed


NEW = {}


def introduced(repo, a):
    """Names A declares that no file under src/ had at A's parent."""
    if a["sha"] not in NEW:
        added, _ = lines(repo, a["sha"])
        names = set()
        for line in added:
            names.update(TYPE_DECL.findall(line))
            m = MEMBER_DECL.match(line)
            if m:
                names.add(m.group(1))
        NEW[a["sha"]] = {n for n in names if len(n) >= 4 and
                         git(repo, "grep", "-q", "-w", "-F", n, a["sha"] + "^", "--", "src", check=False).returncode != 0}
    return NEW[a["sha"]]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo", required=True)
    repo = os.path.expanduser(ap.parse_args().repo)
    all_commits = [c for c in commits(repo) if eligible(c)]
    used, lists = set(), {"uses": [], "same file": []}
    for i in range(len(all_commits) - 1, 0, -1):
        if all(len(l) >= PER_LIST for l in lists.values()):
            break
        b = all_commits[i]
        if b["sha"] in used:
            continue
        b_code = {f for f in b["files"] if f.endswith(".cs") and not is_test(f)}
        b_words = set(WORD.findall("\n".join(lines(repo, b["sha"])[0])))
        earlier = [c for c in reversed(all_commits[max(0, i - BACK):i]) if c["sha"] not in used]
        a = next((c for c in earlier if introduced(repo, c) & b_words), None)
        kind = "uses"
        if a is None:
            kind = "same file"
            a = next((c for c in earlier if b_code & set(c["files"])), None)
        if a is None or len(lists[kind]) >= PER_LIST:
            continue
        patch = git(repo, "show", "--no-color", "--format=", "--binary", b["sha"]).stdout
        if not applies(repo, patch, a["sha"]) or not applies(repo, patch, a["sha"] + "^"):
            continue
        used.update([a["sha"], b["sha"]])
        lists[kind].append({
            "a": a["sha"], "aSubject": a["subject"], "b": b["sha"], "bSubject": b["subject"],
            "sharedFiles": sorted(b_code & set(a["files"])), "bFiles": b["files"], "uses": sorted(introduced(repo, a) & b_words),
        })
    json.dump({"range": RANGE, "perList": PER_LIST, "lists": lists}, sys.stdout, indent=2)
    sys.stdout.write("\n")


if __name__ == "__main__":
    main()
