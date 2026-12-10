## Stopped: a conflict on `195eb28953` (SON-2)

Building `release/5b-6-1796842015` for `release5b/uat`: cherry-picking `195eb28953` "SON-2: Disable response cache in authentication endpoints" clashed with a ticket this release leaves out. Nothing is pushed; the branch waits in `.stangent/releases/release-5b-6-1796842015/worktree`.

- **`src/Sonarr.Http/Middleware/CacheableSpecification.cs`**, no line on the branch, lines 36–49 in the commit: with a ticket this release leaves out. The branch's lines were last changed by `1169741c54` "New: Use ASP.NET Core instead of Nancy", naming no ticket. The commit was written on `f9b03cc6ed` "SON-1: Fixed: Don't cache media covers that aren't downloaded" (SON-1), which this release leaves out.

**Your choice:**

- Take the ticket's version of each clash: `stangent release continue --take ticket --branch release/5b-6-1796842015`
- Keep the branch's (the target's) version of each clash: `stangent release continue --take target --branch release/5b-6-1796842015`
- Drop SON-2 from the release: `stangent release drop SON-2 --branch release/5b-6-1796842015`
- Fix the files by hand in .stangent/releases/release-5b-6-1796842015/worktree, then carry on: `stangent release continue --branch release/5b-6-1796842015`

**The AI's rewrite of SON-2: passed code's four checks.** Added the same check as the original: requests to /login, /logout, /loggedout and /reset-password are not cacheable. The only difference is where it sits. The target still has the older MediaCover handling that the left-out SON-1 changed, so I put the check after the /signalr check and left the MediaCover code alone. I did not bring over any of SON-1's changes.

- ✅ files: 1 file(s), each SON-2's or where a left-out commit moved it from
- ✅ builds: it builds
- ✅ suite: Tests on `635b1f41aa`: the full suite, passed in 1m35s (5989 tests).
- ✅ ownTests: SON-2 adds or changes no test

Read it beside the original (`git -C /Users/hohkokyoung/stangent-bench/sonarr-release-5b/.stangent/releases/release-5b-6-1796842015/rewrite diff --cached HEAD`, and `git show 195eb28953`): accept it with `stangent release continue --rewrite --branch release/5b-6-1796842015`, or reject it with `stangent release drop SON-2 --branch release/5b-6-1796842015`.
