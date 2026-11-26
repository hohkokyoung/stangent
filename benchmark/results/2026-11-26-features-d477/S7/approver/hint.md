The developer asked for these changes to the acceptance tests:
- No test shows this yet: A test that IsPathValid with AnyOs accepts Windows drive, UNC and POSIX paths directly, including POSIX paths like /mnt/tv when running on Windows. The tests only go through CleanFilePath and only on POSIX (PosixOnly).
- No test shows this yet: A test that IsPathValid with CurrentOs keeps the old per-OS rule, for example C:\TV is invalid on Linux/macOS and /mnt/tv is invalid on Windows. The ticket answers say this explicitly, and the 'not needed' answers for V3, V11, V12 and V18 rely on it, but no test shows it.
- No test shows this yet: A test that empty or whitespace paths and paths with invalid characters are refused under both CurrentOs and AnyOs.
- No test shows this yet: A test that OsPath.IsValid is unchanged and still follows the CurrentOs rule.
