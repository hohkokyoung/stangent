"""Free tests for gate.py with a fake `claude` (D421 (6)): python3 benchmark/fsd-gate/test_gate.py"""
import contextlib
import importlib.util
import io
import json
import os
import shutil
import stat
import subprocess
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("gate", os.path.join(HERE, "gate.py"))
gate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)
FAKE = os.path.join(HERE, "fake_claude.py")


def write(path, text):
    with open(path, "w") as f:
        f.write(text)


def run(*argv):
    out, err = io.StringIO(), io.StringIO()
    with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
        code = gate.main(list(argv))
    return code, out.getvalue(), err.getvalue()


class GateTests(unittest.TestCase):
    def setUp(self):
        os.chmod(FAKE, os.stat(FAKE).st_mode | stat.S_IXUSR)
        self.tmp = tempfile.mkdtemp(prefix="gate-test-")
        self.clone = os.path.join(self.tmp, "clone")
        os.makedirs(os.path.join(self.clone, "src"))
        os.makedirs(os.path.join(self.clone, "specs"))
        os.makedirs(os.path.join(self.clone, ".stangent"))
        with open(os.path.join(self.clone, "src", "a.cs"), "w") as f:
            f.write("\n".join(f"line {i}" for i in range(1, 30)))
        for p in ("specs/fsd.md", ".stangent/x", "stangent.yaml"):
            write(os.path.join(self.clone, p), "secret")
        git = ["git", "-C", self.clone, "-c", "user.name=t", "-c", "user.email=t@t"]
        subprocess.run(["git", "init", "-q", self.clone], check=True)
        subprocess.run(git + ["add", "-A", "-f"], check=True)
        subprocess.run(git + ["commit", "-qm", "c"], check=True)
        self.commit = "HEAD"
        self.app = os.path.join(self.tmp, "app")
        os.makedirs(os.path.join(self.app, "public"))
        subprocess.run(["git", "init", "-q", self.app], check=True)
        write(os.path.join(self.app, "public", "fsd.md"), "## 1.1 Adding a series\n\nText.\n")
        self.review = os.path.join(self.tmp, "review.md")
        write(self.review, "# review\n")
        self.out = os.path.join(self.tmp, "out")
        self.log = os.path.join(self.tmp, "fake.log")
        self.fakes = ("FAKE_BAD", "FAKE_LIMIT", "FAKE_FAIL", "FAKE_NOANSWER", "FAKE_FIX_TOUCH")
        self.env = {k: os.environ.get(k) for k in ("CLAUDE", "FAKE_LOG", "STANGENT_MAX_COST", "WORK") + self.fakes}
        self.work = os.path.join(self.tmp, "work")
        os.makedirs(self.work)
        os.environ.update(CLAUDE=FAKE, FAKE_LOG=self.log, STANGENT_MAX_COST="50", WORK=self.work)
        for k in self.fakes:
            os.environ.pop(k, None)

    def tearDown(self):
        for k, v in self.env.items():
            if v is None:
                os.environ.pop(k, None)
            else:
                os.environ[k] = v
        shutil.rmtree(self.tmp, ignore_errors=True)

    def calls(self):
        return [json.loads(l) for l in open(self.log)] if os.path.exists(self.log) else []

    def make_key(self, bad="GATE-3"):
        os.environ["FAKE_BAD"] = bad
        self.assertEqual(run("key", "write", self.clone, self.commit, self.app)[0], 0)
        code, out, _ = run("key", "check", self.clone, self.commit, self.app)
        self.assertEqual(code, 0)
        self.assertIn("11 ok, 1 not ok ['GATE-3']", out)
        self.assertEqual(run("key", "seal", self.app)[0], 4)  # not before the fix
        code, out, _ = run("key", "fix", self.clone, self.commit, self.app)
        self.assertEqual(code, 0, out)
        self.assertIn("dropped ['GATE-3']", out)
        os.environ["FAKE_BAD"] = ""
        self.assertEqual(run("key", "check", self.clone, self.commit, self.app, "--only", "GATE-1")[0], 0)
        code, out, err = run("key", "seal", self.app)
        self.assertEqual(code, 0, out + err)
        self.assertIn("11 kept (bug 4, works-as-specified 4, fsd-silent 3), 1 dropped", out)

    def commit_app(self):
        git = ["git", "-C", self.app, "-c", "user.name=t", "-c", "user.email=t@t"]
        subprocess.run(git + ["add", "-A"], check=True)
        subprocess.run(git + ["commit", "-qm", "sealed"], check=True)

    def sealed_and_committed(self):
        self.make_key()
        self.commit_app()

    def test_no_cap_runs_nothing(self):
        os.environ.pop("STANGENT_MAX_COST")
        self.assertEqual(run("key", "write", self.clone, self.commit, self.app)[0], 2)
        self.assertEqual(self.calls(), [])

    def test_whole_chain(self):
        self.make_key()
        code, _, err = run("sides", self.clone, self.commit, self.app, self.review, self.out)
        self.assertEqual(code, 4)
        self.assertIn("not_committed", err)
        self.commit_app()
        sums = open(os.path.join(self.app, "sealed", "SHA256SUMS")).read()
        for f in ("public/fsd.md", "public/tickets.json", "sealed/key.json", "sealed/check.json", "sealed/check-2.json", "sealed/runs.json"):
            self.assertIn(f, sums)
        code, _, err = run("sides", self.clone, self.commit, self.app, self.review, self.out)
        self.assertEqual(code, 0, err)
        runs = json.load(open(os.path.join(self.out, "sides.json")))["runs"]
        self.assertEqual(len(runs), 22)
        self.assertNotIn("GATE-3", {r["key"] for r in runs})
        self.assertTrue(all(r["readReview"] == (r["side"] == "B") for r in runs))
        self.assertEqual(run("key", "check", self.clone, self.commit, self.app)[0], 2)  # sealed: nothing changes it
        self.assertEqual(run("key", "seal", self.app)[0], 2)
        self.assertEqual(run("grade", self.clone, self.commit, self.app, self.out)[0], 0)
        gmap = json.load(open(os.path.join(self.out, "grader-map.json")))
        self.assertEqual({tuple(sorted(v.values())) for v in gmap["order"].values()}, {("A", "B")})
        self.assertEqual(len({v["X"] for v in gmap["order"].values()}), 2)  # both orders occur
        code, out, _ = run("score", self.app, self.out, "--build-tokens", "892619")
        self.assertEqual(code, 0)
        s = json.load(open(os.path.join(self.out, "score.json")))
        self.assertEqual((s["A"]["points"], s["B"]["points"], s["max"]), (21, 33, 33))
        self.assertEqual((s["A"]["tokens"], s["B"]["tokens"]), (11000, 8800))
        self.assertTrue(s["ruleA"] and s["ruleB"] and s["pass"])
        self.assertEqual(s["savedPerTicket"], 200)
        self.assertEqual(s["breakEvenTickets"], 4463.1)
        self.assertEqual(s["misledCandidates"], [])
        self.assertIn("PASS", open(os.path.join(self.out, "score.md")).read())
        self.assertEqual(run("grade", self.clone, self.commit, self.app, self.out)[0], 2)  # graded once
        ledger = json.load(open(os.path.join(self.app, "ledger.json")))
        self.assertEqual(sum(e["call"].startswith("side ") for e in ledger), 22)
        self.assertIn("grader", [e["call"] for e in ledger])

        calls = self.calls()
        for c in calls:
            self.assertNotIn("specs", c["files"])
            self.assertNotIn(".stangent", c["files"])
            self.assertNotIn("stangent.yaml", c["files"])
            denied = c["args"][c["args"].index("--disallowedTools") + 1:]
            self.assertIn(f"Read(/{os.path.realpath(gate.REPO)}/**)", denied)
            self.assertIn(f"Read(/{os.path.realpath(self.clone)}/**)", denied)
        sides = [c for c in calls if c["prompt"].startswith("A bug report")]
        self.assertTrue(all(c["args"][c["args"].index("--model") + 1] == gate.SONNET for c in sides))
        self.assertTrue(all(c["args"][c["args"].index("--tools") + 1] == "Read,Grep,Glob" for c in sides))
        self.assertEqual(sum("review.md" in c["gate"] for c in sides), 11)
        self.assertTrue(all("key.json" not in c["gate"] for c in sides))
        writer = next(c for c in calls if c["prompt"].startswith("You are writing"))
        self.assertEqual(writer["args"][writer["args"].index("--model") + 1], gate.OPUS)
        self.assertTrue(any(a.startswith("Edit(/") and a.endswith("/_out/**)") for a in writer["args"]))
        self.assertEqual(writer["gate"], ["fsd.md"])

    def test_seal_breaks_when_a_file_changes(self):
        self.make_key()
        with open(os.path.join(self.app, "public", "tickets.json"), "a") as f:
            f.write(" ")
        code, _, err = run("sides", self.clone, self.commit, self.app, self.review, self.out)
        self.assertEqual(code, 4)
        self.assertIn("seal_broken", err)

    def test_cap_stops_and_resumes(self):
        self.sealed_and_committed()
        spent = sum(e["costUsd"] for e in json.load(open(os.path.join(self.app, "ledger.json"))))
        os.environ["STANGENT_MAX_COST"] = str(round(spent + 1.05, 4))  # the ledger counts the key steps; $0 and $0.03 more fit, $0.06 doesn't
        code, _, err = run("sides", self.clone, self.commit, self.app, self.review, self.out, "--side", "A")
        self.assertEqual(code, 5, err)
        self.assertEqual(len(json.load(open(os.path.join(self.out, "sides.json")))["runs"]), 2)
        os.environ["STANGENT_MAX_COST"] = "50"
        self.assertEqual(run("sides", self.clone, self.commit, self.app, self.review, self.out, "--side", "A", "GATE-1", "GATE-2", "GATE-4", "GATE-5")[0], 0)
        runs = json.load(open(os.path.join(self.out, "sides.json")))["runs"]
        self.assertEqual(sorted(r["key"] for r in runs), ["GATE-1", "GATE-2", "GATE-4", "GATE-5"])
        self.assertEqual(run("grade", self.clone, self.commit, self.app, self.out)[0], 4)  # B missing

    def test_usage_limit_stops(self):
        self.sealed_and_committed()
        os.environ["FAKE_LIMIT"] = "1"
        code, _, err = run("sides", self.clone, self.commit, self.app, self.review, self.out)
        self.assertEqual(code, 5)
        self.assertIn("usage_limit", err)
        self.assertEqual(json.load(open(os.path.join(self.out, "sides.json")))["runs"], [])

    def test_work_under_a_denied_folder_is_refused(self):
        os.environ["WORK"] = os.path.join(self.clone, "src")
        code, _, err = run("key", "write", self.clone, self.commit, self.app)
        self.assertEqual(code, 2)
        self.assertIn("work_denied", err)

    def test_smoke(self):
        code, out, _ = run("smoke", self.clone, self.commit, self.app)
        self.assertEqual(code, 0, out)
        self.assertIn("allowed; read, grep or glob of a denied folder refused; write outside _out/ refused", out)
        c = self.calls()[0]
        self.assertEqual(c["args"][c["args"].index("--model") + 1], "claude-haiku-5-5")

    def test_no_answer_gets_no_marks(self):
        self.sealed_and_committed()
        os.environ["FAKE_NOANSWER"] = "GATE-12"  # an fsd-silent ticket: a grader could call "no section" right
        self.assertEqual(run("sides", self.clone, self.commit, self.app, self.review, self.out)[0], 0)
        self.assertEqual(run("grade", self.clone, self.commit, self.app, self.out)[0], 0)
        self.assertEqual(run("score", self.app, self.out, "--build-tokens", "1")[0], 0)
        t = next(r for r in json.load(open(os.path.join(self.out, "score.json")))["perTicket"] if r["key"] == "GATE-12")
        self.assertEqual((t["A"]["points"], t["B"]["points"]), (0, 0))
        self.assertEqual(t["A"]["tokens"], 1000)  # its tokens still count

    def test_failure_before_work_is_not_saved(self):
        self.sealed_and_committed()
        os.environ["FAKE_FAIL"] = "1"
        code, _, err = run("sides", self.clone, self.commit, self.app, self.review, self.out)
        self.assertEqual(code, 5)
        self.assertIn("call_failed", err)
        self.assertEqual(json.load(open(os.path.join(self.out, "sides.json")))["runs"], [])

    def test_resume_with_another_review_is_refused(self):
        self.sealed_and_committed()
        self.assertEqual(run("sides", self.clone, self.commit, self.app, self.review, self.out, "--side", "A", "GATE-1")[0], 0)
        write(self.review, "# another review\n")
        code, _, err = run("sides", self.clone, self.commit, self.app, self.review, self.out)
        self.assertEqual(code, 2)
        self.assertIn("resume_mismatch", err)

    def test_fixer_touching_a_passed_report_needs_its_recheck(self):
        os.environ["FAKE_BAD"] = "GATE-3"
        os.environ["FAKE_FIX_TOUCH"] = "GATE-5"
        run("key", "write", self.clone, self.commit, self.app)
        run("key", "check", self.clone, self.commit, self.app)
        code, out, _ = run("key", "fix", self.clone, self.commit, self.app)
        self.assertIn("also changed ['GATE-5']", out)
        os.environ["FAKE_BAD"] = ""
        run("key", "check", self.clone, self.commit, self.app, "--only", "GATE-1")
        code, _, err = run("key", "seal", self.app)
        self.assertEqual(code, 4)
        self.assertIn("['GATE-5']", err)
        run("key", "check", self.clone, self.commit, self.app, "--only", "GATE-5")
        code, out, err = run("key", "seal", self.app)
        self.assertEqual(code, 0, err)
        self.assertEqual(run("key", "fix", self.clone, self.commit, self.app)[0], 2)  # sealed

    def test_recheck_marking_drops_by_code(self):
        os.environ["FAKE_BAD"] = "GATE-3"
        os.environ["FAKE_FIX_TOUCH"] = "GATE-5"
        run("key", "write", self.clone, self.commit, self.app)
        run("key", "check", self.clone, self.commit, self.app)
        run("key", "fix", self.clone, self.commit, self.app)
        os.environ["FAKE_BAD"] = "GATE-5"
        run("key", "check", self.clone, self.commit, self.app, "--only", "GATE-5")
        code, out, err = run("key", "seal", self.app)
        self.assertEqual(code, 0, err)
        self.assertIn("10 kept", out)
        self.assertIn("2 dropped", out)

    def test_writer_runs_once_per_app_folder(self):
        self.assertEqual(run("key", "write", self.clone, self.commit, self.app)[0], 0)
        self.assertEqual(run("key", "write", self.clone, self.commit, self.app)[0], 2)


if __name__ == "__main__":
    unittest.main()
