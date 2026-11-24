#!/usr/bin/env python3
"""D426 (5): run a sealed key (the developers' test-file diff) on a copy of some code, and say only counts.

usage: keyrun.py run <dir> <app> <out.json> (--patch <key.patch> [--base-files <ref>] | --names-from <key.patch>)
       keyrun.py build <dir> <app> <out.json> --names-from <key.patch>
       keyrun.py count <key.patch>

`run` works in <dir>, a throwaway copy (never a sealed checkout: building the key leaves its tests compiled in bin/ and
obj/). With --patch it applies the key first (`git apply --binary`); with --base-files <ref> too, each file the key
touches is first put back as <ref> has it (a new one removed), so tests Stangent wrote into the same fixture files
can't stop the key applying: the key is scored against the code, not against Stangent's tests. With --names-from it
applies nothing and only takes the key's file names (the commit's own tree, where the key is already in). Then it
builds every test project holding a key fixture (a class in a key file with a test attribute) and runs those fixtures
whole.

Result (written to <out.json>, and printed): result is `passed` (no test of the key's fixtures failed and at least one
passed; a test this platform skips, such as a Windows-only one, is counted as `skipped`, not failed), `failed` (one
failed), `compile-error` (a test project didn't build), `apply-failed`, or `no-tests` (nothing ran),
with counts. Test names never leave this script: a person reads counts, never the key (D421's rule, plan.md).

`build` applies nothing and runs nothing: it builds the test projects holding the key's files (the nearest project above
each), as the code stands: `built`, `compile-error` or `no-project` (the parent builds, plan.md's first pre-check).

`count` prints the key's numbers only: files, fixtures' files, and added test-attribute lines.

Needs `dotnet` and `git` on the path. Standard library only.
"""
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

APPS = {
    # Sonarr builds one project only with its solution folder set; old commits pin packages with advisories published
    # since (benchmark/configs/sonarr.tickets.yaml). Its CI's unit-test filter on macOS and Linux.
    "sonarr": {
        "args": ["-p:SolutionDir={root}/src/", "-p:NuGetAudit=false"],
        "filter": "TestCategory!=ManualTest&TestCategory!=WINDOWS&TestCategory!=IntegrationTest&TestCategory!=AutomationTest",
    },
    "kavita": {"args": ["-p:NuGetAudit=false"], "filter": ""},
}
TEST_ATTR = re.compile(r"\[\s*(Test|TestCase|TestCaseSource|Fact|Theory|InlineData)\b")
ADDED_ATTR = re.compile(r"^\+\s*\[\s*(Test|TestCase|Fact|Theory|InlineData)\b")
CLASS = re.compile(r"\bclass\s+([A-Za-z_][A-Za-z0-9_]*)")
TIMEOUT = int(os.environ.get("KEYRUN_TIMEOUT", "1800"))


def key_files(patch):
    files = []
    for line in patch.splitlines():
        m = re.match(r"^diff --git a/(\S+) b/(\S+)$", line)
        if m:
            files.append(m.group(2))
    return files


def added_attrs(patch):
    return sum(1 for line in patch.splitlines() if ADDED_ATTR.match(line))


def fixtures(root, files):
    """(csproj, class) for each class with a test attribute in a key .cs file, as the file now stands in root."""
    found = []
    for rel in files:
        path = os.path.join(root, rel)
        if not rel.endswith(".cs") or not os.path.isfile(path):
            continue
        text = open(path, encoding="utf-8", errors="replace").read()
        if not TEST_ATTR.search(text):
            continue
        proj = project_of(root, rel)
        if proj is None:
            continue
        for name in CLASS.findall(text):
            # Only classes whose own body holds a test attribute: the text from this class to the next.
            start = text.find("class " + name)
            nxt = CLASS.search(text, start + 6 + len(name))
            body = text[start: nxt.start() if nxt else len(text)]
            if TEST_ATTR.search(body):
                found.append((proj, name))
    return sorted(set(found))


def project_of(root, rel):
    d = os.path.dirname(rel)
    while True:
        full = os.path.join(root, d)
        if os.path.isdir(full):
            projs = sorted(f for f in os.listdir(full) if f.endswith(".csproj"))
            if projs:
                return os.path.join(d, projs[0]) if d else projs[0]
        if not d:
            return None
        d = os.path.dirname(d)


def sh(cmd, cwd, log):
    with open(log, "ab") as out:
        out.write(("\n$ " + " ".join(cmd) + "\n").encode())
        out.flush()
        try:
            return subprocess.run(cmd, cwd=cwd, stdout=out, stderr=subprocess.STDOUT, timeout=TIMEOUT).returncode
        except subprocess.TimeoutExpired:
            out.write(b"\n(timed out)\n")
            return 124


def trx_counts(path):
    """passed, failed, skipped (any other outcome: NotExecuted, Inconclusive …) from a VSTest trx file."""
    passed = failed = other = 0
    tree = ET.parse(path)
    for el in tree.iter():
        if el.tag.endswith("UnitTestResult"):
            outcome = el.get("outcome", "")
            if outcome == "Passed":
                passed += 1
            elif outcome == "Failed":
                failed += 1
            else:
                other += 1
    return passed, failed, other


def put_back(root, files, ref):
    """Each key file as <ref> has it; one <ref> doesn't have is removed."""
    for rel in files:
        has = subprocess.run(["git", "cat-file", "-e", "%s:%s" % (ref, rel)], cwd=root, capture_output=True).returncode == 0
        if has:
            subprocess.run(["git", "checkout", "-q", ref, "--", rel], cwd=root, check=True)
        elif os.path.exists(os.path.join(root, rel)):
            os.remove(os.path.join(root, rel))


def run(root, app, out_path, patch_path=None, base_ref=None, names_from=None):
    root = os.path.abspath(root)
    settings = APPS[app]
    out_dir = os.path.dirname(os.path.abspath(out_path))
    os.makedirs(out_dir, exist_ok=True)
    log = os.path.splitext(out_path)[0] + ".log"
    open(log, "w").close()
    res = {"result": None, "fixtures": 0, "projects": 0, "ran": 0, "passed": 0, "failed": 0, "skipped": 0}
    files = []
    if patch_path:
        patch = open(patch_path, encoding="utf-8", errors="replace").read()
        files = key_files(patch)
        res["keyTestLines"] = added_attrs(patch)
        if base_ref:
            put_back(root, files, base_ref)
        if sh(["git", "apply", "--binary", "--whitespace=nowarn", os.path.abspath(patch_path)], root, log) != 0:
            res["result"] = "apply-failed"
            return finish(res, out_path)
    else:
        patch = open(names_from, encoding="utf-8", errors="replace").read()
        files = key_files(patch)
        res["keyTestLines"] = added_attrs(patch)
    fx = fixtures(root, files)
    res["fixtures"] = len(fx)
    projects = sorted(set(p for p, _ in fx))
    res["projects"] = len(projects)
    if not fx:
        res["result"] = "no-tests"
        return finish(res, out_path)
    args = [a.replace("{root}", root) for a in settings["args"]]
    for proj in projects:
        if sh(["dotnet", "build", proj, "-nologo", "-v", "q"] + args, root, log) != 0:
            res["result"] = "compile-error"
            return finish(res, out_path)
    trx_dir = os.path.join(out_dir, os.path.splitext(os.path.basename(out_path))[0] + "-trx")
    for i, proj in enumerate(projects):
        names = "|".join("FullyQualifiedName~.%s." % c for p, c in fx if p == proj)
        flt = "(%s)&(%s)" % (settings["filter"], names) if settings["filter"] else names
        trx = "key-%d.trx" % i
        sh(["dotnet", "test", proj, "--no-build", "-nologo"] + args
           + ["--filter", flt, "--logger", "trx;LogFileName=" + trx, "--results-directory", trx_dir], root, log)
        path = os.path.join(trx_dir, trx)
        if os.path.isfile(path):
            p, f, o = trx_counts(path)
            res["passed"] += p
            res["failed"] += f
            res["skipped"] += o
    res["ran"] = res["passed"] + res["failed"] + res["skipped"]
    res["result"] = "failed" if res["failed"] else ("passed" if res["passed"] else "no-tests")
    return finish(res, out_path)


def build(root, app, out_path, names_from):
    root = os.path.abspath(root)
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    log = os.path.splitext(out_path)[0] + ".log"
    open(log, "w").close()
    files = key_files(open(names_from, encoding="utf-8", errors="replace").read())
    projects = sorted(set(p for p in (project_of(root, f) for f in files) if p))
    res = {"result": None, "projects": len(projects)}
    if not projects:
        res["result"] = "no-project"
        return finish(res, out_path)
    args = [a.replace("{root}", root) for a in APPS[app]["args"]]
    for proj in projects:
        if sh(["dotnet", "build", proj, "-nologo", "-v", "q"] + args, root, log) != 0:
            res["result"] = "compile-error"
            return finish(res, out_path)
    res["result"] = "built"
    return finish(res, out_path)


def finish(res, out_path):
    with open(out_path, "w") as f:
        json.dump(res, f, indent=1, sort_keys=True)
        f.write("\n")
    print(json.dumps(res, sort_keys=True))
    return 0


def main(argv):
    if len(argv) >= 2 and argv[0] == "count":
        patch = open(argv[1], encoding="utf-8", errors="replace").read()
        files = key_files(patch)
        print(json.dumps({"files": len(files), "csFiles": sum(1 for f in files if f.endswith(".cs")),
                          "keyTestLines": added_attrs(patch)}, sort_keys=True))
        return 0
    if len(argv) == 6 and argv[0] == "build" and argv[4] == "--names-from" and argv[2] in APPS:
        return build(argv[1], argv[2], argv[3], argv[5])
    if len(argv) >= 4 and argv[0] == "run":
        rest = argv[4:]
        opts = {}
        while rest:
            if rest[0] in ("--patch", "--base-files", "--names-from") and len(rest) >= 2:
                opts[rest[0]] = rest[1]
                rest = rest[2:]
            else:
                sys.exit(__doc__)
        if argv[2] not in APPS:
            sys.exit("unknown app %s (known: %s)" % (argv[2], ", ".join(sorted(APPS))))
        if ("--patch" in opts) == ("--names-from" in opts) or ("--base-files" in opts and "--patch" not in opts):
            sys.exit(__doc__)
        return run(argv[1], argv[2], argv[3], opts.get("--patch"), opts.get("--base-files"), opts.get("--names-from"))
    sys.exit(__doc__)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
