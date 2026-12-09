USE [msdb]
GO

DECLARE @MediaSetIds TABLE ([MediaSetId] int NOT NULL PRIMARY KEY);

INSERT INTO @MediaSetIds
SELECT DISTINCT [media_set_id]
FROM [dbo].[backupset]
WHERE [database_name] = N'$(DatabaseName)';

DELETE FROM [dbo].[backupset]
WHERE [media_set_id] IN (SELECT [MediaSetId] FROM @MediaSetIds);

DELETE FROM [dbo].[backupmediafamily]
WHERE [media_set_id] IN (SELECT [MediaSetId] FROM @MediaSetIds);

DELETE FROM [dbo].[backupmediaset]
WHERE [media_set_id] IN (SELECT [MediaSetId] FROM @MediaSetIds);
GO
