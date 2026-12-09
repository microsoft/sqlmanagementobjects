// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using Microsoft.SqlServer.Management.Sdk.Sfc;
using Microsoft.SqlServer.Management.Smo;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace Microsoft.SqlServer.Test.SmoUnitTests
{

    /// <summary>
    /// Tests for the BackupRestoreBase class
    /// </summary>
    [TestClass]
    public class BackupRestoreTests : UnitTestBase
    {
        BackupDeviceList azureBlobDevices = new BackupDeviceList();
        BackupDeviceList s3Devices = new BackupDeviceList();

        private void InitDevices()
        {
            azureBlobDevices.AddDevice("https://myaccount.blob.core.windows.net/mycontainer/my_backup_1.bak", DeviceType.Url);
            azureBlobDevices.AddDevice("https://myaccount.blob.core.windows.net/mycontainer/my_backup_2.bak", DeviceType.Url);
            s3Devices.AddDevice("s3://s3.region-code.amazonaws.com/bucket-name/my_backup_1.bak", DeviceType.Url);
            s3Devices.AddDevice("s3://s3.region-code.amazonaws.com/bucket-name/my_backup_2.bak", DeviceType.Url);
        }

        [TestCategory("Unit")]
        [TestMethod]
        public void BackupDeviceLists_AreAzureBlobBackupRestore()
        {
            InitDevices();
            Assert.That(BackupRestoreBase.IsAzureBlobBackupRestore(azureBlobDevices), Is.True, "Azure blob backup devices weren't recognized as such by the BackupRestoreBase class.");
            Assert.That(BackupRestoreBase.IsAzureBlobBackupRestore(s3Devices), Is.False, "S3 backup devices were recognized as azure blob devices by the BackupRestoreBase class.");
        }

        [TestCategory("Unit")]
        [DataTestMethod]
        [DataRow("{\"s3\":{\"region\":\"us-east-1\"}}", "{\"s3\":{\"region\":\"us-east-1\"}}", 16)]
        [DataRow("{\"s3\":{\"region\":\"O'Brien\"}}", "{\"s3\":{\"region\":\"O''Brien\"}}", 16)]
        [DataRow("{\"s3\":{\"region\":\"Two'Quoted'Parts\"}}", "{\"s3\":{\"region\":\"Two''Quoted''Parts\"}}", 17)]
        [DataRow("{\"s3\":{\"region\":\"\u6771\u4eac'\"}}", "{\"s3\":{\"region\":\"\u6771\u4eac''\"}}", 16)]
        [DataRow(null, null, 16)]
        [DataRow("", "", 16)]
        [DataRow("{\"s3\":{\"region\":\"O'Brien\"}}", null, 15)]
        public void Backup_Script_EscapesOptionsAndPreservesVersionGate(
            string options, string expectedOptions, int serverMajorVersion)
        {
            var server = ServerTests.GetDesignModeServer(serverMajorVersion);
            var backup = new Backup { Database = "TestDb", Options = options };
            backup.Devices.AddDevice("TestBackup", DeviceType.LogicalDevice);

            var script = backup.Script(server);

            var expectedScript = "BACKUP DATABASE [TestDb] TO  [TestBackup] " +
                "WITH NOFORMAT, NOINIT, NOSKIP, REWIND, NOUNLOAD,  STATS = 10";
            if (!string.IsNullOrEmpty(expectedOptions))
            {
                expectedScript += $", BACKUP_OPTIONS = N'{expectedOptions}'";
            }
            Assert.That(script, Is.EqualTo(expectedScript),
                "The full backup script must escape options without changing empty-value or version handling.");
        }

        [TestCategory("Unit")]
        [DataTestMethod]
        [DataRow("{\"s3\":{\"region\":\"us-east-1\"}}", "{\"s3\":{\"region\":\"us-east-1\"}}", 16)]
        [DataRow("{\"s3\":{\"region\":\"O'Brien\"}}", "{\"s3\":{\"region\":\"O''Brien\"}}", 16)]
        [DataRow("{\"s3\":{\"region\":\"Two'Quoted'Parts\"}}", "{\"s3\":{\"region\":\"Two''Quoted''Parts\"}}", 17)]
        [DataRow("{\"s3\":{\"region\":\"\u6771\u4eac'\"}}", "{\"s3\":{\"region\":\"\u6771\u4eac''\"}}", 16)]
        [DataRow(null, null, 16)]
        [DataRow("", "", 16)]
        [DataRow("{\"s3\":{\"region\":\"O'Brien\"}}", null, 15)]
        public void Restore_Script_EscapesOptionsAndPreservesVersionGate(
            string options, string expectedOptions, int serverMajorVersion)
        {
            var server = ServerTests.GetDesignModeServer(serverMajorVersion);
            var restore = new Restore { Database = "TestDb", Options = options };
            restore.Devices.AddDevice("TestBackup", DeviceType.LogicalDevice);

            var expectedScript = "RESTORE DATABASE [TestDb] FROM  [TestBackup] WITH  NOUNLOAD,  STATS = 10";
            if (!string.IsNullOrEmpty(expectedOptions))
            {
                expectedScript += $",  RESTORE_OPTIONS = N'{expectedOptions}'";
            }

            Assert.That(restore.Script(server), Is.EqualTo(new[] { expectedScript }),
                "Restore options must be a single escaped literal, with empty values and older targets unchanged.");
        }

        [TestCategory("Unit")]
        [TestMethod]
        public void Restore_Script_PreservesManagedInstanceWithClauseGate()
        {
            var server = ServerTests.GetDesignModeServer(16,
                Management.Common.DatabaseEngineType.Standalone, Management.Common.DatabaseEngineEdition.SqlManagedInstance);
            var restore = new Restore { Database = "TestDb", Options = "{\"region\":\"O'Brien\"}" };
            restore.Devices.AddDevice("TestBackup", DeviceType.LogicalDevice);

            Assert.That(restore.Script(server),
                Is.EqualTo(new[] { "RESTORE DATABASE [TestDb] FROM  [TestBackup]" }),
                "Managed Instance must continue to omit the WITH clause, including restore options.");
        }

        [TestCategory("Unit")]
        [DataTestMethod]
        [DataRow("TestDb", "TestDb", "N'TestDb'", true, false)]
        [DataRow("O'Brien", "O'Brien", "N'O''Brien'", true, false)]
        [DataRow("\u6570\u636e\u5e93'Name]", "\u6570\u636e\u5e93'Name]]", "N'\u6570\u636e\u5e93''Name]'", true, false)]
        [DataRow("O'Brien", "O'Brien", "N'O''Brien'", false, false)]
        [DataRow("O'Brien", "O'Brien", "N'O''Brien'", true, true)]
        public void Backup_Script_MaintenancePlan_EscapesPreferredReplicaDatabaseName(
            string databaseName, string expectedIdentifier, string expectedLiteral,
            bool checkForHadr, bool ignoreReplicaType)
        {
            var server = ServerTests.GetDesignModeServer(17);
            ((IAlienObject)server).SetPropertyValue(nameof(server.IsHadrEnabled), typeof(bool), true);
            var database = new Database(server, databaseName);
            ((IAlienObject)database).SetPropertyValue(nameof(Database.AvailabilityGroupName), typeof(string), "TestGroup");
            server.Databases.Add(database);
            var backup = new Backup(checkForHADRMaintPlan: checkForHadr)
            {
                Database = databaseName,
                IgnoreReplicaType = ignoreReplicaType
            };
            backup.Devices.AddDevice("TestBackup", DeviceType.LogicalDevice);

            var script = backup.Script(server);

            var expectedScript = $"BACKUP DATABASE [{expectedIdentifier}] TO  [TestBackup] " +
                "WITH NOFORMAT, NOINIT, NOSKIP, REWIND, NOUNLOAD,  STATS = 10";
            if (checkForHadr && !ignoreReplicaType)
            {
                var nl = System.Environment.NewLine;
                expectedScript = $"DECLARE @preferredReplica int{nl}{nl}" +
                    $"SET @preferredReplica = (SELECT [master].sys.fn_hadr_backup_is_preferred_replica({expectedLiteral})){nl}{nl}" +
                    $"IF (@preferredReplica = 1){nl}BEGIN{nl}    {expectedScript}{nl}END";
            }
            Assert.That(script, Is.EqualTo(expectedScript),
                "The full maintenance-plan script must escape database literals separately from identifiers and preserve replica-check flags.");
        }
    }
}
