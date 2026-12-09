USE [master]
RESTORE DATABASE [$(DatabaseName)] FROM  URL = N'https://test.windows.net/sample/FULL/Data_FULL_NewFork.bak' WITH  FILE = 1,  NORECOVERY,  NOUNLOAD
RESTORE LOG [$(DatabaseName)] FROM  URL = N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_13.trn' WITH  FILE = 1,  NORECOVERY,  NOUNLOAD
RESTORE LOG [$(DatabaseName)] FROM  URL = N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_14.trn' WITH  FILE = 1,  NORECOVERY,  NOUNLOAD
RESTORE LOG [$(DatabaseName)] FROM  URL = N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_15.trn' WITH  FILE = 1,  NOUNLOAD,  STOPAT = N'2026-01-01T00:22:30'
