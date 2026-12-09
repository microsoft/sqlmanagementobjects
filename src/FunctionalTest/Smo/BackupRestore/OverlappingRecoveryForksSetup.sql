USE [msdb]
GO

DECLARE @Backups TABLE
(
    [Ordinal] int NOT NULL,
    [MediaUuid] uniqueidentifier NOT NULL,
    [BackupSetUuid] uniqueidentifier NOT NULL,
    [PhysicalDeviceName] nvarchar(260) NOT NULL,
    [BackupType] char(1) NOT NULL,
    [FirstLsn] numeric(25, 0) NOT NULL,
    [LastLsn] numeric(25, 0) NOT NULL,
    [CheckpointLsn] numeric(25, 0) NOT NULL,
    [DatabaseBackupLsn] numeric(25, 0) NOT NULL,
    [BackupStartDate] datetime NOT NULL,
    [FirstRecoveryForkId] uniqueidentifier NOT NULL,
    [RecoveryForkId] uniqueidentifier NOT NULL,
    [ForkPointLsn] numeric(25, 0) NULL
);

DECLARE @OldFork uniqueidentifier = NEWID();
DECLARE @NewFork uniqueidentifier = NEWID();
DECLARE @DatabaseGuid uniqueidentifier = NEWID();
DECLARE @FamilyGuid uniqueidentifier = NEWID();

INSERT INTO @Backups
VALUES
    -- Establish the old fork and advance its LSN beyond the new fork.
    (1, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_FULL_OldFork.bak', 'D', 100, 800, 800, 800, '2026-01-01T00:00:00', @OldFork, @OldFork, NULL),
    (2, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_OldFork.trn', 'L', 800, 1200, 800, 800, '2026-01-01T00:10:00', @OldFork, @OldFork, NULL),

    -- Establish the new fork and two consecutive log backups.
    (3, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_FULL_NewFork.bak', 'D', 100, 900, 900, 900, '2026-01-01T00:20:00', @NewFork, @NewFork, NULL),
    (4, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_13.trn', 'L', 900, 950, 900, 900, '2026-01-01T00:21:00', @NewFork, @NewFork, NULL),
    (5, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_14.trn', 'L', 950, 1000, 950, 900, '2026-01-01T00:22:00', @NewFork, @NewFork, NULL),

    -- Make the old fork the most recent backup before the requested time.
    (6, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_OldFork_Late.trn', 'L', 1200, 1300, 1200, 800, '2026-01-01T00:22:15', @OldFork, @OldFork, NULL),

    -- This new-fork log covers the requested time from 00:22:00 to 00:23:00.
    (7, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_15.trn', 'L', 1000, 1050, 1000, 900, '2026-01-01T00:23:00', @NewFork, @NewFork, NULL),

    -- Provide a new-fork full backup that is valid only after the fork point.
    (8, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_FULL_CrossingNewFork.bak', 'D', 100, 1400, 1400, 1400, '2026-01-01T00:24:00', @NewFork, @NewFork, NULL),

    -- Span the fork transition so points before and after it require different predecessors.
    (9, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_CrossingFork.trn', 'L', 1300, 1500, 1400, 1400, '2026-01-01T00:30:00', @OldFork, @NewFork, 1350),

    -- Give the older fork a higher LSN than the latest chronological chain.
    (10, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_OldFork_HighLsn.trn', 'L', 2000, 2100, 2000, 800, '2026-01-01T00:29:00', @OldFork, @OldFork, NULL),

    -- Create same-time anchors where the old fork has the higher LSN.
    (11, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_OldFork_ExactTime.trn', 'L', 2100, 2300, 2100, 800, '2026-01-01T00:32:00', @OldFork, @OldFork, NULL),
    (12, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_ExactTime.trn', 'L', 1500, 1600, 1500, 1400, '2026-01-01T00:32:00', @NewFork, @NewFork, NULL),

    -- Make the first coverage-matching log lead to a disconnected predecessor.
    (13, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_OrphanPredecessor.trn', 'L', 2900, 3000, 2900, 1400, '2026-01-01T00:33:00', @NewFork, @NewFork, NULL),

    -- Put four disconnected logs before the valid containing log on the same path.
    (14, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_Invalid1.trn', 'L', 3000, 3050, 3000, 1400, '2026-01-01T00:35:00', @NewFork, @NewFork, NULL),
    (15, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_Invalid2.trn', 'L', 3100, 3150, 3100, 1400, '2026-01-01T00:36:00', @NewFork, @NewFork, NULL),
    (16, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_Invalid3.trn', 'L', 3200, 3250, 3200, 1400, '2026-01-01T00:37:00', @NewFork, @NewFork, NULL),
    (17, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_Invalid4.trn', 'L', 3300, 3350, 3300, 1400, '2026-01-01T00:38:00', @NewFork, @NewFork, NULL),
    (18, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_Valid5.trn', 'L', 1600, 1700, 1600, 1400, '2026-01-01T00:39:00', @NewFork, @NewFork, NULL),

    -- Make a disconnected log chronologically newer than the complete chain.
    (19, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NewFork_DisconnectedLatest.trn', 'L', 3400, 3450, 3400, 1400, '2026-01-01T00:41:00', @NewFork, @NewFork, NULL),

    -- A crossing log whose exact old-fork predecessor is post-PIT, while its
    -- range-compatible new-fork full backup is pre-PIT.
    (20, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_FULL_CrossingRangePredecessor.bak', 'D', 100, 2600, 2600, 2600, '2026-01-01T00:30:15', @NewFork, @NewFork, NULL),
    (21, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_CrossingExactPredecessor.trn', 'L', 2400, 2500, 2400, 800, '2026-01-01T00:30:45', @OldFork, @OldFork, NULL),
    (22, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_CrossingExactAfterPit.trn', 'L', 2500, 2700, 2600, 2600, '2026-01-01T00:31:00', @OldFork, @NewFork, 2550),

    -- A non-crossing log whose exact predecessor is post-PIT, while its
    -- range-compatible full backup is pre-PIT.
    (23, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_FULL_NonCrossingRangePredecessor.bak', 'D', 100, 3600, 3600, 3600, '2026-01-01T00:42:15', @NewFork, @NewFork, NULL),
    (24, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NonCrossingExactPredecessor.trn', 'L', 3400, 3500, 3400, 1400, '2026-01-01T00:42:45', @NewFork, @NewFork, NULL),
    (25, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_NonCrossingExactAfterPit.trn', 'L', 3500, 3700, 3600, 3600, '2026-01-01T00:43:00', @NewFork, @NewFork, NULL),

    -- The higher-LSN differential is compatible with the anchor but has no
    -- retained base full; the lower-LSN full provides the complete chain.
    (26, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_FULL_Backtracking.bak', 'D', 100, 4400, 4400, 4400, '2026-01-01T00:44:00', @NewFork, @NewFork, NULL),
    (27, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_DIFF_BacktrackingOrphan.dif', 'I', 100, 4500, 4400, 9999, '2026-01-01T00:45:00', @NewFork, @NewFork, NULL),
    (28, NEWID(), NEWID(), N'https://test.windows.net/sample/FULL/Data_LOG_BacktrackingAnchor.trn', 'L', 4300, 4600, 4400, 4400, '2026-01-01T00:46:00', @NewFork, @NewFork, NULL);

BEGIN TRY
BEGIN TRANSACTION;

INSERT INTO [dbo].[backupmediaset]
(
    [media_uuid],
    [media_family_count],
    [software_name],
    [software_vendor_id],
    [MTF_major_version],
    [mirror_count],
    [is_password_protected],
    [is_compressed]
)
SELECT
    [MediaUuid],
    1,
    N'Microsoft SQL Server',
    4608,
    1,
    1,
    0,
    1
FROM @Backups
ORDER BY [Ordinal];

INSERT INTO [dbo].[backupmediafamily]
(
    [media_set_id],
    [family_sequence_number],
    [media_family_id],
    [media_count],
    [physical_device_name],
    [device_type],
    [physical_block_size],
    [mirror]
)
SELECT
    [media_set_id],
    1,
    [BackupSetUuid],
    1,
    [PhysicalDeviceName],
    9,
    65536,
    0
FROM @Backups AS backups
INNER JOIN [dbo].[backupmediaset] AS mediaSet
    ON mediaSet.[media_uuid] = backups.[MediaUuid];

DECLARE @CurrentOrdinal int = 1;
DECLARE @LastOrdinal int = (SELECT MAX([Ordinal]) FROM @Backups);

WHILE @CurrentOrdinal <= @LastOrdinal
BEGIN
INSERT INTO [dbo].[backupset]
(
    [backup_set_uuid],
    [media_set_id],
    [first_family_number],
    [first_media_number],
    [last_family_number],
    [last_media_number],
    [catalog_family_number],
    [catalog_media_number],
    [position],
    [software_vendor_id],
    [user_name],
    [software_major_version],
    [software_minor_version],
    [software_build_version],
    [time_zone],
    [mtf_minor_version],
    [first_lsn],
    [last_lsn],
    [checkpoint_lsn],
    [database_backup_lsn],
    [database_creation_date],
    [backup_start_date],
    [backup_finish_date],
    [type],
    [sort_order],
    [code_page],
    [compatibility_level],
    [database_version],
    [backup_size],
    [database_name],
    [server_name],
    [machine_name],
    [flags],
    [unicode_locale],
    [unicode_compare_style],
    [collation_name],
    [is_password_protected],
    [recovery_model],
    [has_bulk_logged_data],
    [is_snapshot],
    [is_readonly],
    [is_single_user],
    [has_backup_checksums],
    [is_damaged],
    [begins_log_chain],
    [has_incomplete_metadata],
    [is_force_offline],
    [is_copy_only],
    [first_recovery_fork_guid],
    [last_recovery_fork_guid],
    [fork_point_lsn],
    [database_guid],
    [family_guid],
    [compressed_backup_size]
)
SELECT
    backups.[BackupSetUuid],
    mediaSet.[media_set_id],
    1,
    1,
    1,
    1,
    1,
    1,
    1,
    4608,
    N'test',
    16,
    0,
    1000,
    0,
    0,
    backups.[FirstLsn],
    backups.[LastLsn],
    backups.[CheckpointLsn],
    backups.[DatabaseBackupLsn],
    '2026-01-01T00:00:00',
    backups.[BackupStartDate],
    DATEADD(SECOND, 1, backups.[BackupStartDate]),
    backups.[BackupType],
    0,
    0,
    160,
    957,
    1024,
    N'$(DatabaseName)',
    N'TestServer',
    N'TestServer',
    528,
    1033,
    196609,
    N'SQL_Latin1_General_CP1_CI_AS',
    0,
    N'FULL',
    0,
    0,
    0,
    0,
    1,
    0,
    0,
    0,
    0,
    0,
    backups.[FirstRecoveryForkId],
    backups.[RecoveryForkId],
    backups.[ForkPointLsn],
    @DatabaseGuid,
    @FamilyGuid,
    1024
FROM @Backups AS backups
INNER JOIN [dbo].[backupmediaset] AS mediaSet
    ON mediaSet.[media_uuid] = backups.[MediaUuid]
WHERE backups.[Ordinal] = @CurrentOrdinal;

    SET @CurrentOrdinal += 1;
END;

COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;

    THROW;
END CATCH;
GO
