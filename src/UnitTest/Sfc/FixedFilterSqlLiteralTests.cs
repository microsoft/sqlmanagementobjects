// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System.Collections;
using System.Collections.Generic;
using Microsoft.SqlServer.Management.Sdk.Sfc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;
using SqlEnum = Microsoft.SqlServer.Management.Smo;

namespace Microsoft.SqlServer.Test.SfcUnitTests
{
    [TestClass]
    public class FixedFilterSqlLiteralTests
    {
        public static IEnumerable<object[]> FixedFilterTestCases
        {
            get
            {
                var stringCases = new[]
                {
                    new[] { "Name", "O'Brien", "N'O''Brien'" },
                    new[] { "Schema", "Owner's schema", "N'Owner''s schema'" },
                    new[] { "Domain", "Owner's domain", "N'Owner''s domain'" },
                    new[] { "Name", "索引 O''Brien", "N'索引 O''''Brien'" },
                    new[] { "Name", "", "N''" },
                    new[] { "Name", "ordinary", "N'ordinary'" }
                };
                foreach (var testCase in stringCases)
                {
                    yield return new object[]
                    {
                        $"Object[@{testCase[0]}='{Urn.EscapeString(testCase[1])}']", testCase[0], testCase[2]
                    };
                }
                yield return new object[] { "Object[@ID=42]", "ID", "42" };
                yield return new object[] { "Object[@ID=0]", "ID", "0" };
                yield return new object[] { "Object", "Name", null };
            }
        }

        [DataTestMethod]
        [TestCategory("Unit")]
        [DynamicData(nameof(FixedFilterTestCases), DynamicDataSourceType.Property)]
        public void Sfc_fixed_filter_encodes_strings_once_and_preserves_nonstring_and_missing_values(
            string urn, string field, string expectedLiteral)
        {
            using var assertContext = new NUnit.Framework.Internal.TestExecutionContext.IsolatedContext();
            var obj = new TestSqlObject();
            obj.Initialize(null, new Urn(urn).XPathExpression[0]);
            Assert.That(obj.GetFixedFilterValue(field), Is.EqualTo(expectedLiteral),
                $"Sfc fixed filter value for {urn}");

            var link = new LinkMultiple { No = "1" };
            link.SetSqlExpression("SELECT {0}");
            link.SetLinkFields(new ArrayList
            {
                new LinkField { Type = LinkFieldType.Filter, Field = field, Value = "NULL" }
            });
            Assert.That(link.GetSqlExpression(obj), Is.EqualTo("SELECT " + (expectedLiteral ?? "NULL")),
                $"Sfc fixed filter substitution for {urn}");
        }

        [DataTestMethod]
        [TestCategory("Unit")]
        [DynamicData(nameof(FixedFilterTestCases), DynamicDataSourceType.Property)]
        public void SqlEnum_fixed_filter_encodes_strings_once_and_preserves_nonstring_and_missing_values(
            string urn, string field, string expectedLiteral)
        {
            using var assertContext = new NUnit.Framework.Internal.TestExecutionContext.IsolatedContext();
            var obj = new SqlEnum.SqlObjectBase();
            obj.Initialize(null, new Urn(urn).XPathExpression[0]);
            Assert.That(obj.GetFixedFilterValue(field), Is.EqualTo(expectedLiteral),
                $"SqlEnum fixed filter value for {urn}");

            var link = new SqlEnum.LinkMultiple { No = "1" };
            link.SetSqlExpression("SELECT {0}");
            link.SetLinkFields(new ArrayList
            {
                new SqlEnum.LinkField { Type = SqlEnum.LinkFieldType.Filter, Field = field, Value = "NULL" }
            });
            Assert.That(link.GetSqlExpression(obj), Is.EqualTo("SELECT " + (expectedLiteral ?? "NULL")),
                $"SqlEnum fixed filter substitution for {urn}");
        }

        private sealed class TestSqlObject : SqlObjectBase
        {
        }
    }
}
