{
 "ok": false,
 "error": {
  "message": "it sits. The target still has the older MediaCover handling that the left-out SON-1 changed, so I put the check after the /signalr check and left the MediaCover code alone. I did not bring over any of SON-1's changes.\n\n- ✅ files: 1 file(s), each SON-2's or where a left-out commit moved it from\n- ✅ builds: it builds\n- ✅ suite: Tests on `635b1f41aa`: the full suite, passed in 1m35s (5989 tests).\n- ✅ ownTests: SON-2 adds or changes no test\n\nRead it beside the original (`git -C /Users/hohkokyoung/stangent-bench/sonarr-release-5b/.stangent/releases/release-5b-6-1796842015/rewrite diff --cached HEAD`, and `git show 195eb28953`): accept it with `stangent release continue --rewrite --branch release/5b-6-1796842015`, or reject it with `stangent release drop SON-2 --branch release/5b-6-1796842015`.\n"
 }
}