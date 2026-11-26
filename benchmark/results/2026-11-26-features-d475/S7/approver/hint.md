The developer asked for these changes to the acceptance tests:
- No test shows this yet: A test that CleanFilePath still rejects (throws on) paths that stay invalid under AnyOs: a relative path like tv/show, 'C:' with no separator, and 'C:/x' (forward slash after the colon).
- No test shows this yet: A test that a \\ path containing a forward slash is not treated as UNC (the developer's stated exception).
- No test shows this yet: A test that a POSIX absolute path like /mnt/tv is still accepted by CleanFilePath on any OS (no regression).
- No test shows this yet: A test that CurrentOs validation is unchanged: IsPathValid with CurrentOs still rejects the other OS's style (Windows path on Linux/macOS, POSIX path on Windows). The 'not needed' answers for V2, V3, V11, V12 and V18 rely on this and no test pins it. A guard test on a caller such as PathValidator or OsPath.IsValid would show it.
