The developer asked for these changes to the acceptance tests:
- No test shows this yet: Accepting POSIX/Unix paths (e.g. /mnt/tv) as valid when running on Windows (the other direction of cross-OS).
- No test shows this yet: Rejecting clearly invalid paths (relative paths, empty strings, malformed Windows paths like 'C:' without separator or mixed formats) so validation is not just loosened.
- No test shows this yet: Regression coverage that native-OS paths are still valid.
