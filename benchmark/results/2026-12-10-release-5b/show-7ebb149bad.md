{
 "ok": false,
 "error": {
  "message": "'t touch SON-1's other files (frontend, MediaInfoFormatter, VideoFileInfoReader) or its test. I also dropped the old `SchemaRevision >= 14` skip, as the original does. It is untested: I couldn't build or run anything.\n\n- ✅ files: 1 file(s), each SON-2's or where a left-out commit moved it from\n- ✅ builds: it builds\n- ✅ suite: Tests on `5e881447c6`: the full suite, passed in 1m36s (5567 tests).\n- ✅ ownTests: SON-2 adds or changes no test\n\nRead it beside the original (`git -C /Users/hohkokyoung/stangent-bench/sonarr-release-5b/.stangent/releases/release-5b-4-1796841533/rewrite diff --cached HEAD`, and `git show 883abf64ff`): accept it with `stangent release continue --rewrite --branch release/5b-4-1796841533`, or reject it with `stangent release drop SON-2 --branch release/5b-4-1796841533`.\n"
 }
}