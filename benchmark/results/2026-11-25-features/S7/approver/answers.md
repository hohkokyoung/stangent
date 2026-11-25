Yes to all your proposed answers:
1. Yes: on any host, both Windows paths (drive letter or UNC) and POSIX paths (starting with /) count as valid absolute paths. Relative paths stay invalid.
2. Yes, it is valid on Windows as a POSIX path, as OsPath already parses it.
3. Test string.IsPathValid() and OsPath.IsValid at unit level. Malformed paths (empty, relative, or with illegal characters) stay invalid.
