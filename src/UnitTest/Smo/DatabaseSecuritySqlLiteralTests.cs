// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Sdk.Sfc;
using Microsoft.SqlServer.Management.Smo;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace Microsoft.SqlServer.Test.SmoUnitTests
{
    /// <summary>
    /// Tests SQL literal encoding during database-owner security evaluation.
    /// </summary>
    [TestClass]
    [TestCategory("Unit")]
    public class DatabaseSecuritySqlLiteralTests : UnitTestBase
    {
        [DataTestMethod]
        [DataRow(@"DOMAIN\Owner", @"DOMAIN\Owner", true)]
        [DataRow(@"DOMAIN\O'Brien", @"DOMAIN\O''Brien", true)]
        [DataRow("DOMAIN\\\u540d'Owner]", "DOMAIN\\\u540d''Owner]", true)]
        [DataRow(@"DOMAIN\Owner", @"DOMAIN\Owner", false)]
        [DataRow(@"DOMAIN\O'Brien", @"DOMAIN\O''Brien", false)]
        [DataRow("DOMAIN\\\u540d'Owner]", "DOMAIN\\\u540d''Owner]", false)]
        public void DatabaseSecurity_IsOwnerSysadmin_EscapesWindowsOwner(string owner, string expectedOwner, bool hasMatchingLogin)
        {
            var connection = new ServerConnection
            {
                ServerInstance = "unit-test-server.invalid",
                ConnectTimeout = 1,
                ServerVersion = new ServerVersion(17, 0),
                TrueName = "captureOnly",
                DatabaseEngineType = DatabaseEngineType.Standalone,
                DatabaseEngineEdition = DatabaseEngineEdition.Enterprise,
                IsFabricServer = false,
                SqlExecutionModes = SqlExecutionModes.CaptureSql
            };
            var server = new Management.Smo.Server(connection);
            server.m_comparer = new Management.Smo.StringComparer(string.Empty, 1033);
            // Adding a synthetic login must not enumerate existing server logins.
            server.Logins.initialized = true;
            if (hasMatchingLogin)
            {
                server.Logins.Add(new Login(server, owner) { LoginType = LoginType.WindowsUser });
            }
            var database = new Database(server, "TestDb");
            ((IAlienObject)database).SetPropertyValue(nameof(Database.Owner), typeof(string), owner);
            var adapter = new DatabaseSecurityAdapter(database);

            // Capture-only execution returns no dataset; the batch is captured before the result is read.
            Assert.Throws<NullReferenceException>(() => { var result = adapter.IsOwnerSysadmin; });

            var expectedQuery =
                "create table #t1 ([account name] sysname, type nvarchar(10), privilege nvarchar(10), [mapped login name] sysname, [permission path] nvarchar(512))\n" +
                $"insert into #t1 exec xp_logininfo N'{expectedOwner}', 'all'\n" +
                "select * from #t1 where LOWER([privilege]) = 'admin'\n" +
                "drop table #t1";
            Assert.That(connection.CapturedSql.Text, Is.EqualTo(new[] { expectedQuery }),
                "The owner must remain one literal argument, independently of the fixed all argument.");
        }

        [TestMethod]
        public void DatabaseSecurity_IsOwnerSysadmin_WithoutOwnerDoesNotQuery()
        {
            var server = ServerTests.GetDesignModeServer(17);
            var database = new Database(server, "TestDb");
            ((IAlienObject)database).SetPropertyValue(nameof(Database.Owner), typeof(string), string.Empty);
            server.ConnectionContext.SqlExecutionModes = SqlExecutionModes.CaptureSql;

            Assert.That(new DatabaseSecurityAdapter(database).IsOwnerSysadmin, Is.False,
                "Missing owners must retain the existing false result.");
            Assert.That(server.ConnectionContext.CapturedSql.Text, Is.Empty,
                "Missing owners must not trigger account-info SQL.");
        }
    }
}
