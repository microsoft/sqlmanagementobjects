// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.SqlServer.Management.Smo;
using Microsoft.SqlServer.Test.Manageability.Utils;
using Microsoft.SqlServer.Test.Manageability.Utils.TestFramework;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace Microsoft.SqlServer.Test.SMO.BackupRestore
{
    [TestClass]
    public class BackupRestoreTests : SqlTestBase
    {
        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise)]
        public void PageRestorePlanner_restores_database_page()
        {
            ExecuteWithDbDrop(db =>
            {
                if (db.RecoveryModel != RecoveryModel.Full)
                {
                    db.RecoveryModel = RecoveryModel.Full;
                    db.Alter();
                }
                var table = db.CreateTable("tbl");
                table.InsertDataToTable(1000);
                db.TakeFullBackup();
                // we have to fake some suspect pages
                var fileId = db.FileGroups["PRIMARY"].Files[0].ID;
                ServerContext.ConnectionContext.ExecuteNonQuery($"insert into msdb.dbo.suspect_pages(database_id, file_id, page_id, event_type, error_count) values({db.ID}, {fileId}, 10, 1, 1 )");
                try
                {
                    var planner = new PageRestorePlanner(db)
                    {
                        TailLogBackupFile = Path.Combine(db.PrimaryFilePath, $"PageRestore{Guid.NewGuid()}.log")
                    };
                    Assert.That(planner.SuspectPages.Select(p => (p.FileID, p.PageID)), Is.EquivalentTo(new[] { (fileId, 10) }), "planner.SuspectPages");
                    var plan = planner.CreateRestorePlan();
                    plan.Execute();
                    var suspectPages = PageRestorePlanner.GetSuspectPages(db);
                    Assert.That(suspectPages, Is.Empty, "GetSuspectPages after plan.Execute");
                }
                finally
                {
                    this.ServerContext.ConnectionContext.ExecuteNonQuery($"delete from msdb.dbo.suspect_pages where database_id = {db.ID}");
                }
            });
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise)]
        public void DatabaseRestorePlanner_restores_database()
        {
            ExecuteWithDbDrop(db =>
            {
                var table = db.CreateTable("tbl");
                table.InsertDataToTable(1000);
                db.TakeFullBackup();
                var table2 = db.CreateTable("gone");
                table.InsertDataToTable(1000);
                table.Drop();
                var planner = new DatabaseRestorePlanner(db.Parent, db.Name)
                {
                    TailLogBackupFile = Path.Combine(db.PrimaryFilePath, $"DbRestore{Guid.NewGuid()}.log"),
                    BackupTailLog = true,
                    TailLogWithNoRecovery = true
                };
                var plan = planner.CreateRestorePlan();
                plan.Execute();
                db.Tables.Refresh();
                Assert.That(db.Tables.Cast<Table>().Select(t => t.Name), Has.Member(table.Name), $"table {table.Name} should be recovered");
                Assert.That(db.Tables.Cast<Table>().Select(t => t.Name), Has.No.Member(table2.Name), $"table {table2.Name} should be gone");
            });
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        // Verifies that during a point in time restore a newer backup with a last LSN that is in the middle of the intended restore range wont break the restore plan
        public void DatabaseRestorePlanner_restore_database_plan_NewerOutOfSequencePointInTime()
        {
            DateTime pointInTime = new DateTime(2021, 03, 26, 21, 30, 0);
            DatabaseRestorePlanner_GeneratePlan("NewerOutOfSequenceSetup.sql", "NewerOutOfSequencePointInTimePlan.sql", "NewerOutOfSequenceCleanup.sql", pointInTime);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        // Verifies that during a point in time restore an older backup with a last LSN in the middle of the intended restore range wont break the restore plan
        public void DatabaseRestorePlanner_restore_database_plan_OlderOutofSequencePointInTime()
        {
            DateTime pointInTime = new DateTime(2021, 04, 19, 00, 15, 0);
            DatabaseRestorePlanner_GeneratePlan("OlderOutOfSequenceSetup.sql", "OlderOutOfSequencePointInTimePlan.sql", "OlderOutOfSequenceCleanup.sql", pointInTime);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        // Verifies that a full backup that started before a Log backup will still be correctly selected for the backup chain
        public void DatabaseRestorePlanner_restore_database_plan_LongFullBackup()
        {
            DatabaseRestorePlanner_GeneratePlan("LongFullBackupSetup.sql", "LongFullBackupPlan.sql", "LongFullBackupCleanup.sql");
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_restore_database_plan_uses_recovery_fork_containing_point_in_time()
        {
            // The late old-fork backup starts before this time, while the next
            // new-fork log is the backup whose coverage contains it.
            string databaseName = $"Data_{Guid.NewGuid():N}";
            DateTime pointInTime = new DateTime(2026, 01, 01, 00, 22, 30);
            DatabaseRestorePlanner_GeneratePlan("OverlappingRecoveryForksSetup.sql", "OverlappingRecoveryForksPointInTimePlan.sql", "OverlappingRecoveryForksCleanup.sql", pointInTime, databaseName);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_restore_database_plan_uses_starting_fork_before_crossing_log_fork_point()
        {
            string databaseName = $"Data_{Guid.NewGuid():N}";
            DateTime pointInTime = new DateTime(2026, 01, 01, 00, 23, 30);
            DatabaseRestorePlanner_GeneratePlan("OverlappingRecoveryForksSetup.sql", "CrossingRecoveryForkBeforePointInTimePlan.sql", "OverlappingRecoveryForksCleanup.sql", pointInTime, databaseName);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_restore_database_plan_uses_ending_fork_after_crossing_log_fork_point()
        {
            string databaseName = $"Data_{Guid.NewGuid():N}";
            DateTime pointInTime = new DateTime(2026, 01, 01, 00, 25, 00);
            DatabaseRestorePlanner_GeneratePlan("OverlappingRecoveryForksSetup.sql", "CrossingRecoveryForkAfterPointInTimePlan.sql", "OverlappingRecoveryForksCleanup.sql", pointInTime, databaseName);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_restore_database_plan_uses_latest_chain_when_point_in_time_is_after_latest_log()
        {
            string databaseName = $"Data_{Guid.NewGuid():N}";
            DateTime pointInTime = new DateTime(2026, 01, 01, 00, 40, 00);
            DatabaseRestorePlanner_GeneratePlan("OverlappingRecoveryForksSetup.sql", "RecoveryForkAfterLatestLogPointInTimePlan.sql", "OverlappingRecoveryForksCleanup.sql", pointInTime, databaseName);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_restore_database_plan_uses_covered_fork_at_exact_point_in_time()
        {
            string databaseName = $"Data_{Guid.NewGuid():N}";
            DateTime pointInTime = new DateTime(2026, 01, 01, 00, 32, 00);
            DatabaseRestorePlanner_GeneratePlan("OverlappingRecoveryForksSetup.sql", "RecoveryForkExactPointInTimePlan.sql", "OverlappingRecoveryForksCleanup.sql", pointInTime, databaseName);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_restore_database_plan_checks_beyond_four_disconnected_logs()
        {
            string databaseName = $"Data_{Guid.NewGuid():N}";
            DateTime pointInTime = new DateTime(2026, 01, 01, 00, 34, 00);
            DatabaseRestorePlanner_GeneratePlan("OverlappingRecoveryForksSetup.sql", "RecoveryForkFifthCandidatePointInTimePlan.sql", "OverlappingRecoveryForksCleanup.sql", pointInTime, databaseName);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_restore_database_plan_skips_disconnected_latest_backup()
        {
            string databaseName = $"Data_{Guid.NewGuid():N}";
            DateTime pointInTime = new DateTime(2026, 01, 01, 00, 42, 00);
            DatabaseRestorePlanner_GeneratePlan("OverlappingRecoveryForksSetup.sql", "RecoveryForkAfterLatestLogPointInTimePlan.sql", "OverlappingRecoveryForksCleanup.sql", pointInTime, databaseName);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_restore_database_plan_uses_crossing_range_predecessor_before_point_in_time()
        {
            string databaseName = $"Data_{Guid.NewGuid():N}";
            DateTime pointInTime = new DateTime(2026, 01, 01, 00, 30, 30);
            DatabaseRestorePlanner_GeneratePlan("OverlappingRecoveryForksSetup.sql", "CrossingRecoveryForkRangePredecessorPlan.sql", "OverlappingRecoveryForksCleanup.sql", pointInTime, databaseName);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_restore_database_plan_uses_non_crossing_range_predecessor_before_point_in_time()
        {
            string databaseName = $"Data_{Guid.NewGuid():N}";
            DateTime pointInTime = new DateTime(2026, 01, 01, 00, 42, 30);
            DatabaseRestorePlanner_GeneratePlan("OverlappingRecoveryForksSetup.sql", "NonCrossingRecoveryForkRangePredecessorPlan.sql", "OverlappingRecoveryForksCleanup.sql", pointInTime, databaseName);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_restore_database_plan_backtracks_from_orphan_differential()
        {
            string databaseName = $"Data_{Guid.NewGuid():N}";
            DateTime pointInTime = new DateTime(2026, 01, 01, 00, 45, 30);
            DatabaseRestorePlanner_GeneratePlan("OverlappingRecoveryForksSetup.sql", "RecoveryForkBacktrackingPointInTimePlan.sql", "OverlappingRecoveryForksCleanup.sql", pointInTime, databaseName);
        }

        [TestMethod]
        [SupportedServerVersionRange(Edition = Management.Common.DatabaseEngineEdition.Enterprise, MinMajor = 15)]
        public void DatabaseRestorePlanner_fixture_setup_rolls_back_media_records_on_failure()
        {
            ExecuteTest(() =>
            {
                string fixtureName = $"RestorePlannerRollback_{Guid.NewGuid():N}";
                const string backupInsertMarker = "DECLARE @CurrentOrdinal int = 1;";
                const string softwareNameMarker = "N'Microsoft SQL Server'";
                const string failureMessage = "Injected restore-planner fixture failure.";
                string setupScript;
                using (StreamReader reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("OverlappingRecoveryForksSetup.sql")))
                {
                    setupScript = reader.ReadToEnd();
                }

                Assert.That(setupScript, Does.Contain(backupInsertMarker), "The failure must be injected before backup history is inserted.");
                Assert.That(setupScript, Does.Contain(softwareNameMarker), "Media records must be tagged for isolated verification and cleanup.");
                setupScript = setupScript
                    .Replace("$(DatabaseName)", fixtureName)
                    .Replace(softwareNameMarker, $"N'{fixtureName}'")
                    .Replace(backupInsertMarker, $"THROW 50000, N'{failureMessage}', 1;\n{backupInsertMarker}");

                try
                {
                    Assert.That(() => ServerContext.ConnectionContext.ExecuteNonQuery(setupScript),
                        Throws.InstanceOf<Management.Common.ExecutionFailureException>()
                            .With.InnerException.Property("Message").Contains(failureMessage),
                        "Setup must rethrow the injected failure after rolling back.");

                    var remainingRecords = ServerContext.ConnectionContext.ExecuteWithResults($@"
SELECT
    (SELECT COUNT(*) FROM msdb.dbo.backupmediaset WHERE software_name = N'{fixtureName}') AS MediaSets,
    (SELECT COUNT(*)
     FROM msdb.dbo.backupmediafamily AS family
     INNER JOIN msdb.dbo.backupmediaset AS mediaSet ON mediaSet.media_set_id = family.media_set_id
     WHERE mediaSet.software_name = N'{fixtureName}') AS MediaFamilies;").Tables[0].Rows[0];
                    Assert.That(remainingRecords["MediaSets"], Is.EqualTo(0), "Failed setup must not leave media sets in msdb.");
                    Assert.That(remainingRecords["MediaFamilies"], Is.EqualTo(0), "Failed setup must not leave media families in msdb.");
                }
                finally
                {
                    ServerContext.ConnectionContext.ExecuteNonQuery($@"
DELETE family
FROM msdb.dbo.backupmediafamily AS family
INNER JOIN msdb.dbo.backupmediaset AS mediaSet ON mediaSet.media_set_id = family.media_set_id
WHERE mediaSet.software_name = N'{fixtureName}';
DELETE FROM msdb.dbo.backupmediaset WHERE software_name = N'{fixtureName}';");
                }
            });
        }

        private void DatabaseRestorePlanner_GeneratePlan(string setupFilename, string expectedPlanFilename, string cleanupFilename, DateTime? pointInTime = null, string databaseName = "Data")
        {
            ExecuteTest(() =>
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                string cleanupScript;
                using (StreamReader reader = new StreamReader(asm.GetManifestResourceStream(cleanupFilename)))
                {
                    cleanupScript = reader.ReadToEnd().Replace("$(DatabaseName)", databaseName);
                }
                try
                {
                    // Run the clean up script before setup to make sure nothing will interfere. in a clean environment this effects 0 rows
                    ServerContext.ConnectionContext.ExecuteNonQuery(cleanupScript);
                    string setupScript;
                    using (StreamReader reader = new StreamReader(asm.GetManifestResourceStream(setupFilename)))
                    {
                        setupScript = reader.ReadToEnd().Replace("$(DatabaseName)", databaseName);
                    }
                    ServerContext.ConnectionContext.ExecuteNonQuery(setupScript);
                    DatabaseRestorePlanner planner = pointInTime.HasValue ? 
                        new DatabaseRestorePlanner(ServerContext, databaseName, pointInTime.Value, tailLogBackupFile:null):
                        new DatabaseRestorePlanner(ServerContext, databaseName);
                    RestorePlan plan = planner.CreateRestorePlan();
                    string actualScript = plan.Script().ToSingleString();
                    string expectedScript;
                    using (StreamReader reader = new StreamReader(asm.GetManifestResourceStream(expectedPlanFilename)))
                    {
                        expectedScript = reader.ReadToEnd().Replace("$(DatabaseName)", databaseName).FixNewLines();
                    }
                    Assert.That(actualScript, Is.EqualTo(expectedScript), $"Restore plan should match expected plan");
                }
                finally
                {
                    ServerContext.ConnectionContext.ExecuteNonQuery(cleanupScript);
                }
            });
        }
    }
}
