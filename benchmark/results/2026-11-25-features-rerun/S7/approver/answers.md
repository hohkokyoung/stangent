Yes to all your proposed answers:
1. Yes. IsPathValid and OsPath.IsValid accept a well-formed path of either OS form on any OS, so C:\TV\Show and /mnt/tv are both valid everywhere.
2. Reject empty or whitespace paths, relative paths (e.g. tv/show, ..\tv), and paths with illegal characters or mixed forms (e.g. C:/tv\show with a null character), whichever OS form they are written in.
3. Only the unit rules in PathExtensions.IsPathValid and OsPath.IsValid, in NzbDrone.Common.Test.
