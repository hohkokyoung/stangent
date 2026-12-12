#!/usr/bin/env python3
"""Phase 7b bar 1b (D630, D632): run `stangent release plan` on real Sonarr commit pairs and score it against the truth.

  run_pairs.py --repo ~/Projects/stangent-bench/sonarr --pairs pairs.json --work ~/Projects/stangent-bench/sonarr-release-1b \\
               --stangent "dotnet <bin>/stangent.dll" --out benchmark/results/<date>-release-1b

For each pair from pick_pairs.py, in a git worktree of the clone (its branches named release1b/*):

1. `uat` is A's parent. `dev` is A, its message keyed SON-1, then B on top, keyed SON-2. The dev tree must build (the whole
   solution), else the pair is invalid and the next candidate of its list is taken: so the only thing `uat` + B lacks is A.
2. The plan: `stangent release plan SON-2 --source release1b/dev --to release1b/uat`, the map of dev's tip built as the CLI
   builds it. The prediction: a finding that SON-2 needs SON-1, kind "added" (won't build without it, D627). "Changed"
   findings are counted and shown, not scored: D627 says a change runs on the target's older version, often fine.
3. The truth: `uat` + B (cherry-picked, no commit). Doesn't build: B needs A. Builds: B's own test classes (the test files B
   adds or changes) run with Sonarr's filter; failing is reported, passing (or no tests of its own) is "builds and passes".
4. The score: every pair that doesn't build must be predicted (missed = 0), and pairs predicted that build and pass (false
   flags) are at most 3 of 10.

Takes the first 5 valid pairs of each list ("uses", "same file"); a list with fewer fills from the other. Writes results.json
after every pair, so a stopped run shows what it did. Changes only the worktree and its release1b/* branches.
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

YAML = """version: 1
detectorSettings:
  jobs:
    jobInterfaces: ["NzbDrone.Core.Messaging.Commands.IExecute`1"]
  publish-handle:
    handlerInterfaces: ["NzbDrone.Core.Messaging.Events.IHandle`1", "NzbDrone.Core.Messaging.Events.IHandleAsync`1", "NzbDrone.Core.Messaging.Commands.IExecute`1"]
"""
TEST_FILTER = "TestCategory!=ManualTest&TestCategory!=WINDOWS&TestCategory!=IntegrationTest&TestCategory!=AutomationTest"
WHO = ["-c", "user.name=Bench", "-c", "user.email=bench@example.invalid", "-c", "commit.gpgsign=false"]


def run(cmd, cwd, env=None, timeout=3600):
    p = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, env=env, timeout=timeout)
    return p.returncode, p.stdout, p.stderr


def git(work, *args, check=True):
    code, out, err = run(["git", *WHO, *args], work)
    if check and code != 0:
        raise RuntimeError(f"git {' '.join(args)}: {err}")
    return out.strip()


def local_files(work, global_json):
    shutil.copyfile(global_json, os.path.join(work, "global.json"))
    with open(os.path.join(work, "stangent.yaml"), "w") as f:
        f.write(YAML)


def checkout(work, ref, global_json):
    git(work, "checkout", "-q", "-f", "--detach", ref)
    git(work, "clean", "-q", "-fd", "--", "src")
    local_files(work, global_json)


def build(work, env):
    code, out, err = run(["dotnet", "build", "src/Sonarr.sln", f"-p:SolutionDir={work}/src/", "-p:NuGetAudit=false",
                          "-p:TreatWarningsAsErrors=false", "-v", "q", "-nologo"], work, env)
    errors = sorted(set(re.findall(r"error (CS\d+|MSB\d+|NU\d+): ([^\[\n]*)", out + err)))
    return code == 0, [f"{c}: {m.strip()}" for c, m in errors[:8]]


def own_tests(work, b, env):
    """B's own test classes, run; None when B changes no test file."""
    files = [f for f in git(work, "show", "--name-only", "--format=", b).splitlines() if f.endswith(".cs") and
             any(p.endswith(".Test") for p in f.split("/")) and os.path.exists(os.path.join(work, f))]
    if not files:
        return None
    by_project = {}
    for f in files:
        parts = f.split("/")
        i = max(i for i, p in enumerate(parts) if p.endswith(".Test"))
        folder = os.path.join(work, *parts[:i + 1])
        csproj = next((os.path.join(folder, x) for x in sorted(os.listdir(folder)) if x.endswith(".csproj")), None)
        text = open(os.path.join(work, f), encoding="utf-8", errors="replace").read()
        ns = re.search(r"^\s*namespace\s+([\w.]+)", text, re.M)
        for cls in re.findall(r"\bclass\s+(\w+)", text):
            by_project.setdefault(csproj, set()).add(f"{ns.group(1)}.{cls}" if ns else cls)
    results = []
    for csproj, classes in sorted(by_project.items()):
        if csproj is None:
            continue
        flt = "(" + "|".join(f"FullyQualifiedName~{c}." for c in sorted(classes)) + f")&({TEST_FILTER})"
        code, out, err = run(["dotnet", "test", csproj, "--no-build", "--filter", flt, "-nologo"], work, env)
        summary = re.findall(r"(Passed!|Failed!|No test matches)[^\n]*", out + err)
        results.append({"project": os.path.relpath(csproj, work), "classes": sorted(classes), "passed": code == 0,
                        "summary": summary[-1] if summary else (out + err)[-300:]})
    return results


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo", required=True)
    ap.add_argument("--pairs", required=True)
    ap.add_argument("--work", required=True)
    ap.add_argument("--stangent", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--per-list", type=int, default=5)
    a = ap.parse_args()
    repo, work, out = (os.path.abspath(os.path.expanduser(p)) for p in (a.repo, a.work, a.out))
    os.makedirs(out, exist_ok=True)
    global_json = os.path.join(repo, "global.json")
    pairs = json.load(open(a.pairs))
    env = dict(os.environ, DOTNET_ROLL_FORWARD="Major", DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
               STANGENT_MAP_DIR=os.path.join(os.path.dirname(work), "maps-release-1b"),
               STANGENT_TELEMETRY_DIR=os.path.join(out, ".telemetry"))
    if not os.path.exists(work):
        first = next(iter(pairs["lists"].values()))[0]["a"]
        run(["git", "-C", repo, "worktree", "add", "-q", "--detach", work, first + "^"], repo)

    results = []
    want = a.per_list * len(pairs["lists"])

    def valid_in(kind):
        return sum(1 for r in results if r["valid"] and r["list"] == kind)

    # First each list's own per-list valid pairs; then, if a list ran short, the rest of the candidates fill to the total.
    first = [(k, p, True) for k, l in pairs["lists"].items() for p in l]
    queue = first + [(k, p, False) for k, p, _ in first]
    done = set()

    def save():
        valid = [r for r in results if r["valid"]]
        must = [r for r in valid if r["truth"] == "doesn't build"]
        missed = [r for r in must if not r["predicted"]]
        false = [r for r in valid if r["predicted"] and r["truth"] == "builds and passes"]
        summary = {
            "pairs": len(valid), "doesntBuild": len(must), "testsFail": sum(r["truth"] == "tests fail" for r in valid),
            "buildsAndPasses": sum(r["truth"] == "builds and passes" for r in valid), "predicted": sum(r["predicted"] for r in valid),
            "missed": [r["b"][:10] for r in missed], "falseFlags": [r["b"][:10] for r in false],
            "pass": len(valid) >= want and not missed and len(false) <= 3,
        }
        json.dump({"summary": summary, "pairs": results}, open(os.path.join(out, "results.json"), "w"), indent=2, ensure_ascii=False)
        return summary

    for kind, pair, own in queue:
        if sum(r["valid"] for r in results) >= want:
            break
        if pair["b"] in done or (own and valid_in(kind) >= a.per_list):
            continue
        done.add(pair["b"])
        A, B = pair["a"], pair["b"]
        started = time.time()
        r = {"list": kind, "a": A, "b": B, "aSubject": pair["aSubject"], "bSubject": pair["bSubject"], "uses": pair["uses"]}
        print(f"[{kind}] A {A[:10]} → B {B[:10]} {pair['bSubject'][:60]}", file=sys.stderr, flush=True)
        try:
            # uat = A's parent; dev = A (SON-1) then B (SON-2).
            checkout(work, A + "^", global_json)
            git(work, "branch", "-f", "release1b/uat", "HEAD")
            tree = git(work, "rev-parse", A + "^{tree}")
            a_keyed = git(work, "commit-tree", tree, "-p", A + "^", "-m", f"SON-1: {pair['aSubject']}")
            checkout(work, a_keyed, global_json)
            git(work, "checkout", "-q", "--", "global.json")
            git(work, "cherry-pick", "--no-commit", B)
            git(work, "commit", "-q", "-m", f"SON-2: {pair['bSubject']}")
            git(work, "branch", "-f", "release1b/dev", "HEAD")
            local_files(work, global_json)
            ok, errors = build(work, env)
            r["valid"] = ok
            if not ok:
                r["invalid"] = "dev (A then B) doesn't build: " + "; ".join(errors[:3])
                results.append(r)
                save()
                continue

            code, plan_out, plan_err = run(shlex.split(a.stangent) + ["release", "plan", "SON-2", "--source", "release1b/dev",
                                                                      "--to", "release1b/uat", "--repo", work], work, env)
            with open(os.path.join(out, f"plan-{B[:10]}.json"), "w") as f:
                f.write(plan_out)
            plan = json.loads(plan_out)["result"] if code == 0 else None
            if plan is None:
                r["planError"] = (plan_out + plan_err)[-800:]
            findings = plan["dependencies"]["findings"] if plan else []
            mine = [f for f in findings if f.get("needsKey") == "SON-1"]
            r["predicted"] = any(f["kind"] == "added" for f in mine)
            r["findings"] = [{"kind": f["kind"], "mark": f["mark"], "from": f["from"]["name"], "to": f["to"]["name"],
                              "how": f["how"], "at": f["to"]["at"]} for f in mine]
            r["otherFindings"] = len(findings) - len(mine)
            r["picked"] = [c["subject"] for c in plan["picked"]] if plan else None

            # The truth: uat + B, nothing else.
            checkout(work, "release1b/uat", global_json)
            git(work, "checkout", "-q", "--", "global.json")
            git(work, "cherry-pick", "--no-commit", B)
            local_files(work, global_json)
            ok, errors = build(work, env)
            if not ok:
                r["truth"], r["buildErrors"] = "doesn't build", errors
            else:
                tests = own_tests(work, B, env)
                r["tests"] = tests
                r["truth"] = "tests fail" if tests and not all(t["passed"] for t in tests) else "builds and passes"
            git(work, "reset", "-q", "--hard")
        except (RuntimeError, subprocess.TimeoutExpired, KeyError, ValueError) as e:
            r["valid"], r["invalid"] = False, f"run failed: {e}"
            run(["git", "cherry-pick", "--abort"], work)
            run(["git", "reset", "-q", "--hard"], work)
        r["seconds"] = round(time.time() - started)
        results.append(r)
        s = save()
        print(f"  → {r.get('truth', r.get('invalid'))}; predicted {r.get('predicted')}; {s}", file=sys.stderr, flush=True)
    print(json.dumps(save(), indent=2))


if __name__ == "__main__":
    main()
