"""Free tests for run_rewrites.py's calls to stangent (RL.5): python3 benchmark/releases/test_run_rewrites.py"""
import importlib.util
import os
import shlex
import stat
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
spec = importlib.util.spec_from_file_location("run_rewrites", os.path.join(HERE, "run_rewrites.py"))
rr = importlib.util.module_from_spec(spec)
spec.loader.exec_module(rr)

# A stop summary as `release show --format md` prints it: longer than the 800 characters the old fallback kept.
SUMMARY = "## Stopped before SON-2\n\nThe adapter's summary starts here: AllowedHostsCheck is SON-1's.\n" + "- ✅ a check line\n" * 80


def fake(folder, stdout, code=0):
    """A fake stangent that ignores its arguments, prints `stdout` and exits with `code`."""
    out = os.path.join(folder, "out.txt")
    with open(out, "w", encoding="utf-8") as f:
        f.write(stdout)
    path = os.path.join(folder, "fake-stangent")
    with open(path, "w") as f:
        f.write(f"#!/bin/sh\ncat {shlex.quote(out)}\nexit {code}\n")
    os.chmod(path, os.stat(path).st_mode | stat.S_IEXEC)
    return path


class ShowTests(unittest.TestCase):
    def test_show_md_keeps_the_whole_markdown_not_an_error(self):
        with tempfile.TemporaryDirectory() as d:
            code, text = rr.stangent_md(fake(d, SUMMARY), ["release", "show", "--format", "md"], d, dict(os.environ))
            self.assertEqual(0, code)
            self.assertEqual(SUMMARY, text)

    def test_show_md_failure_keeps_the_envelope(self):
        envelope = '{"ok":false,"error":{"code":"not_found","message":"no release build"}}\n'
        with tempfile.TemporaryDirectory() as d:
            code, text = rr.stangent_md(fake(d, envelope, 1), ["release", "show", "--format", "md"], d, dict(os.environ))
            self.assertEqual(1, code)
            self.assertIn('"not_found"', text)

    def test_unparseable_json_output_is_kept_whole_and_named(self):
        with tempfile.TemporaryDirectory() as d:
            code, result, _ = rr.stangent(fake(d, SUMMARY), ["release", "build"], d, dict(os.environ))
            self.assertFalse(result["ok"])
            self.assertEqual("not_json", result["error"]["code"])
            self.assertIn("The adapter's summary starts here", result["error"]["message"])


if __name__ == "__main__":
    unittest.main()
