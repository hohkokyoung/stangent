Yes to all your proposed answers:
1. Yes: on any OS, both POSIX absolute paths (/mnt/tv) and Windows paths (C:\TV, \\server\share) count as valid.
2. Yes, these stay invalid on every OS; only well-formed absolute paths from the other OS become valid.
3. Limited to validity checks: IsPathValid, OsPath.IsValid and PathValidator.
