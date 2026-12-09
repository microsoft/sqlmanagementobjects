USE [master]
RESTORE DATABASE [$(DatabaseName)] FROM  URL = N'https://test.windows.net/sample/FULL/Data_FULL_OldFork.bak' WITH  FILE = 1,  NORECOVERY,  NOUNLOAD
RESTORE LOG [$(DatabaseName)] FROM  URL = N'https://test.windows.net/sample/FULL/Data_LOG_OldFork.trn' WITH  FILE = 1,  NORECOVERY,  NOUNLOAD
RESTORE LOG [$(DatabaseName)] FROM  URL = N'https://test.windows.net/sample/FULL/Data_LOG_OldFork_Late.trn' WITH  FILE = 1,  NORECOVERY,  NOUNLOAD
RESTORE LOG [$(DatabaseName)] FROM  URL = N'https://test.windows.net/sample/FULL/Data_LOG_CrossingFork.trn' WITH  FILE = 1,  NOUNLOAD,  STOPAT = N'2026-01-01T00:23:30'
