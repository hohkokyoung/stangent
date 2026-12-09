{
 "ok": false,
 "error": {
  "message": "n handler finds the wrapped target by name and calls UnRegister() on it. The only difference from the original is that I left out the BOM removal on the first line of ServiceFactory.cs. I didn't build or run anything.\n\n- ✅ files: 3 file(s), each SON-2's or where a left-out commit moved it from\n- ✅ builds: it builds\n- ✅ suite: Tests on `2353e00194`: the full suite, passed in 1m32s (5533 tests).\n- ✅ ownTests: SON-2 adds or changes no test\n\nRead it beside the original (`git -C /Users/hohkokyoung/stangent-bench/sonarr-release-5b/.stangent/releases/release-5b-9-1796842553/rewrite diff --cached HEAD`, and `git show 929a1bd188`): accept it with `stangent release continue --rewrite --branch release/5b-9-1796842553`, or reject it with `stangent release drop SON-2 --branch release/5b-9-1796842553`.\n"
 }
}