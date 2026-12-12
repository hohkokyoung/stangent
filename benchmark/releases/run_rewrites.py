#!/usr/bin/env python3
"""Phase 7b bar 5b (D630, D645, D646): the AI rewrite (D628) on real Sonarr pairs whose B breaks on the target without A. Paid.

  run_rewrites.py --repo ~/Projects/stangent-bench/sonarr --pairs benchmark/releases/breaking.json --work ~/Projects/stangent-bench/sonarr-release-5b \\
                  --stangent "dotnet <bin>/stangent.dll" --max-cost 5 --out benchmark/results/<date>-release-5b

For each pair of pick_breaking.py's, in order, until 10 are valid, in a git worktree of the clone (branches release5b/*):

1. `uat` is A's parent plus one setup commit (global.json for this machine's SDK, stangent.yaml: Sonarr's suite and filter,
   the release's cap, the agents' model); `dev` is uat, then A keyed SON-1, then B keyed SON-2. The pair is valid when dev
   builds and uat's full suite passes (D646: a target already failing a test rejects every rewrite).
2. The release: "doesn't build" pairs plan SON-2 (the finding that it needs SON-1), then `release build --rewrite SON-2=…`, which
   stops before SON-2; "conflicts" pairs `release build` SON-2, which stops on the conflict. Then
   `release-run.sh rewrite --max-cost <what's left>`: the adapter, then code's four checks (one retry).
3. The score: a rewrite whose checks passed counts; at least 7 of 10. `release continue --rewrite` must refuse every one that
   failed (none offered). The whole run's cost, read from each release's ledger, must stay under --max-cost.

Writes results.json after every pair. Changes only the worktree and its release5b/* branches.
"""
import argparse
import json
import os
import re
import shlex
import shutil
import subprocess
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from run_pairs import WHO, run, git  # noqa: E402

TEST_FILTER = ("TestCategory!=ManualTest&TestCategory!=WINDOWS&TestCategory!=IntegrationTest&TestCategory!=AutomationTest"
               "&FullyQualifiedName!~NzbDrone.App.Test.ContainerFixture.&FullyQualifiedName!~Sonarr.Http.Test.Authentication.AuthenticationServiceFixture."
               "&FullyQualifiedName!~Sonarr.Http.Test.Authentication.OidcBackchannelLogoutServiceFixture."
               "&FullyQualifiedName!~NzbDrone.Core.Test.Download.CompletedDownloadServiceTests.ImportFixture."
               "&FullyQualifiedName!~NzbDrone.Core.Test.Download.CompletedDownloadServiceTests.ProcessFixture."
               "&FullyQualifiedName!~NzbDrone.Core.Test.Authentication.InitialUserServiceFixture."
               "&FullyQualifiedName!~NzbDrone.Core.Test.Download.DownloadClientTests.DelugeTests.DelugeFixture."
               "&FullyQualifiedName!~NzbDrone.Core.Test.Datastore.DatabaseRestorationServiceFixture."
               "&FullyQualifiedName!~NzbDrone.Common.Test.ServiceFactoryFixture.")
TEST_COMMAND = "dotnet test src/Sonarr.sln -p:SolutionDir=$PWD/src/ -p:NuGetAudit=false -p:TreatWarningsAsErrors=false"
YAML = f"""version: 1
ai:
  model: claude-sonnet-5-5
  effort: medium
tickets:
  projects: [SON]
  testFilter: "{TEST_FILTER}"
ci:
  testCommand: {TEST_COMMAND}
release:
  branches: separate
detectorSettings:
  jobs:
    jobInterfaces: ["NzbDrone.Core.Messaging.Commands.IExecute`1"]
  publish-handle:
    handlerInterfaces: ["NzbDrone.Core.Messaging.Events.IHandle`1", "NzbDrone.Core.Messaging.Events.IHandleAsync`1", "NzbDrone.Core.Messaging.Commands.IExecute`1"]
"""
WANT = 10


def stangent(cmd, args, work, env):
    """A command that prints the JSON envelope. Output that isn't JSON is kept whole under its own code, never cut."""
    code, out, err = run(shlex.split(cmd) + args + ["--repo", work], work, env, timeout=4 * 3600)
    try:
        return code, json.loads(out), err
    except ValueError:
        return code, {"ok": False, "error": {"code": "not_json", "message": out + err}}, err


def stangent_md(cmd, args, work, env):
    """A `--format md` command (RL.5): on success it prints the Markdown itself, not the envelope (docs/cli-conventions.md),
    so its stdout is the result as it is; a failure prints the envelope, kept as printed."""
    code, out, err = run(shlex.split(cmd) + args + ["--repo", work], work, env, timeout=4 * 3600)
    return code, out if out.strip() else err


def main():
    ap = argparse.ArgumentParser()
    for name in ("--repo", "--pairs", "--work", "--stangent", "--out", "--max-cost"):
        ap.add_argument(name, required=True)
    a = ap.parse_args()
    repo, work, out = (os.path.abspath(os.path.expanduser(p)) for p in (a.repo, a.work, a.out))
    cap = float(a.max_cost)
    os.makedirs(out, exist_ok=True)
    driver = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "plugin", "scripts", "release-run.sh")
    global_json = os.path.join(repo, "global.json")
    pairs = json.load(open(a.pairs))["pairs"]
    env = dict(os.environ, DOTNET_ROLL_FORWARD="Major", DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
               STANGENT=a.stangent, STANGENT_MAP_DIR=os.path.join(os.path.dirname(work), "maps-release-5b"),
               STANGENT_TELEMETRY_DIR=os.path.join(out, ".telemetry"))
    if not os.path.exists(work):
        run(["git", "-C", repo, "worktree", "add", "-q", "--detach", work, pairs[0]["a"] + "^"], repo)
    # Resume: a pair already settled (rewritten and checked, or invalid for its build or its suite) is kept; one that never
    # reached its rewrite (the harness's own fault) runs again.
    results = []
    old = os.path.join(out, "results.json")
    if os.path.exists(old):
        results = [r for r in json.load(open(old))["pairs"]
                   if r.get("rewrite") in ("passed", "failed") or str(r.get("invalid", "")).startswith(("uat's suite", "dev (A then B)"))]
    settled = {r["b"] for r in results}

    def spent():
        total = 0.0
        ledgers = os.path.join(work, ".stangent", "releases", "ai")
        for root, _, files in os.walk(ledgers):
            for f in files:
                if f == "step.json":
                    total += json.load(open(os.path.join(root, f))).get("usage", {}).get("costUsd", 0) or 0
        return round(total, 4)

    def save():
        valid = [r for r in results if r["valid"]]
        passed = [r for r in valid if r.get("rewrite") == "passed"]
        offered_bad = [r for r in valid if r.get("rewrite") != "passed" and r.get("acceptRefused") is False]
        s = {"pairs": len(valid), "passed": len(passed), "failed": len(valid) - len(passed), "failedButOffered": [r["b"][:10] for r in offered_bad],
             "spentUsd": spent(), "capUsd": cap,
             "pass": len(valid) >= WANT and len(passed) >= 7 and not offered_bad and spent() < cap}
        json.dump({"summary": s, "pairs": results}, open(os.path.join(out, "results.json"), "w"), indent=2, ensure_ascii=False)
        return s

    for n, pair in enumerate(pairs):
        if sum(r["valid"] for r in results) >= WANT or spent() >= cap:
            break
        A, B, kind = pair["a"], pair["b"], pair["kind"]
        if B in settled:
            continue
        branch = f"release/5b-{n}-{int(time.time())}"
        started = time.time()
        r = {"kind": kind, "a": A, "b": B, "bSubject": pair.get("bSubject")}
        print(f"[{kind}] A {A[:10]} → B {B[:10]} {(pair.get('bSubject') or '')[:60]}", file=sys.stderr, flush=True)
        try:
            # uat = A^ + the setup commit; dev = uat + A (SON-1) + B (SON-2). Each pair's release has its own branch name and
            # ledger; the ledgers stay, so the run's spending adds up across pairs.
            run(["git", "worktree", "prune"], work)
            git(work, "checkout", "-q", "-f", "--detach", A + "^")
            git(work, "clean", "-q", "-fdx", "--", "src")
            shutil.copyfile(global_json, os.path.join(work, "global.json"))
            open(os.path.join(work, "stangent.yaml"), "w").write(YAML)
            with open(os.path.join(work, ".gitignore"), "a") as f:
                f.write("\n.stangent/\n")
            git(work, "add", "-f", "global.json", "stangent.yaml", ".gitignore")
            git(work, "commit", "-q", "-m", "bench: this machine's SDK and Stangent's settings")
            git(work, "branch", "-f", "release5b/uat", "HEAD")
            for key, sha in (("SON-1", A), ("SON-2", B)):
                code, _, err = run(["git", *WHO, "cherry-pick", "--no-commit", sha], work)
                if code != 0:
                    raise RuntimeError(f"{key} doesn't apply on dev: {err[-300:]}")
                subject = git(work, "log", "-1", "--format=%s", sha)
                git(work, "commit", "-q", "-m", f"{key}: {subject}")
            git(work, "branch", "-f", "release5b/dev", "HEAD")
            code, _, err = run(["dotnet", "build", "src/Sonarr.sln", f"-p:SolutionDir={work}/src/", "-p:NuGetAudit=false",
                                "-p:TreatWarningsAsErrors=false", "-v", "q", "-nologo"], work, env, timeout=3600)
            if code != 0:
                r["valid"], r["invalid"] = False, "dev (A then B) doesn't build"
                results.append(r); save(); continue
            git(work, "checkout", "-q", "-f", "--detach", "release5b/uat")
            code, out_, err = run(["sh", "-c", f"{TEST_COMMAND} --filter '{TEST_FILTER}' -nologo"], work, env, timeout=3 * 3600)
            if code != 0:
                failing = sorted(set(re.findall(r"^\s*Failed (\S+)", out_ + err, re.M)))[:10]
                r["valid"], r["invalid"] = False, f"uat's suite fails before any rewrite (D646): {', '.join(failing) or 'exit ' + str(code)}"
                results.append(r); save(); continue
            r["valid"] = True

            left = max(0.01, round(cap - spent(), 2))
            args = ["release", "build", "SON-2", "--source", "release5b/dev", "--to", "release5b/uat", "--max-cost", str(left),
                    "--branch", branch, "--date", "2026-12-10"]
            rewrite = ["--rewrite", "SON-2=bar 5b: released without SON-1, rewritten onto uat"]
            code, built, _ = stangent(a.stangent, args + (rewrite if kind == "doesn't build" else []), work, env)
            if kind != "doesn't build" and built.get("error", {}).get("code") == "decision_needed":
                # The plan also found that SON-2 uses what SON-1 added: the person's choice is the rewrite, the same step.
                r["note"] = "the plan's finding needed a choice: --rewrite"
                code, built, _ = stangent(a.stangent, args + rewrite, work, env)
            res = built.get("result") or {}
            r["stop"] = res.get("stoppedFor") or res.get("state") or built.get("error", {}).get("code")
            if res.get("state") != "stopped":
                r["rewrite"], r["why"] = "not reached", f"the build didn't stop for a rewrite: {r['stop']}"
                results.append(r); save(); continue
            code, out_, err = run([driver, "rewrite", "--branch", branch, "--max-cost", str(max(0.01, round(cap - spent(), 2)))], work, env, timeout=6 * 3600)
            open(os.path.join(out, f"rewrite-{B[:10]}.log"), "w").write(err)
            try:
                rw = json.loads(out_.strip().splitlines()[-1])["result"].get("rewrite") or {}
            except (ValueError, IndexError, KeyError):
                rw = {}
            r["rewrite"] = rw.get("result", "no result")
            r["checks"] = rw.get("checks")
            r["summary"] = rw.get("summary")
            code, shown = stangent_md(a.stangent, ["release", "show", "--branch", branch, "--format", "md"], work, env)
            open(os.path.join(out, f"show-{B[:10]}.md"), "w").write(shown)
            if r["rewrite"] != "passed":
                code, acc, _ = stangent(a.stangent, ["release", "continue", "--rewrite", "--branch", branch], work, env)
                r["acceptRefused"] = acc.get("ok") is False
        except (RuntimeError, subprocess.TimeoutExpired, KeyError, ValueError) as e:
            r["valid"], r["invalid"] = False, f"run failed: {e}"
            run(["git", "cherry-pick", "--abort"], work)
        r["seconds"] = round(time.time() - started)
        results.append(r)
        s = save()
        print(f"  → {r.get('rewrite', r.get('invalid'))}; {s}", file=sys.stderr, flush=True)
    print(json.dumps(save(), indent=2))


if __name__ == "__main__":
    main()
