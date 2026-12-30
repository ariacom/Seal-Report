//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Seal.AI;
using Seal.Helpers;
using Seal.Model;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Test
{
    /// <summary>
    /// The level of a text depends on where it is used: SQL of a LINQ model, parameters of a view, SQL saved by a tool. The files are found with their exact name.
    /// </summary>
    [TestClass]
    public class TestCodeContextSecurity
    {
        static Repository _repository;

        [ClassInitialize]
        public static void Init(TestContext context)
        {
            _repository = Repository.Create();
        }

        static string ReportXml(string sources, string models, string views = "")
        {
            return $"<?xml version=\"1.0\"?><Report><Sources>{sources}</Sources><Models>{models}</Models><Views>{views}</Views></Report>";
        }

        static string Source(string guid, string metaGuid, string content = "") => $"<ReportSource><GUID>{guid}</GUID><MetaSourceGUID>{metaGuid}</MetaSourceGUID>{content}</ReportSource>";
        static string Model(string source, string content = "<Restriction>1==1</Restriction>") => $"<ReportModel><GUID>m</GUID><Name>model</Name><SourceGUID>{source}</SourceGUID>{content}</ReportModel>";

        [TestMethod]
        public void SqlOfALinqModelIsCode()
        {
            var linq = _repository.Sources.First(i => i.IsNoSQL).GUID;
            var sql = _repository.Sources.First(i => !i.IsNoSQL).GUID;
            var both = Source("s1", sql) + Source("s2", linq);
            string[] check(string xml, string existing = null) => ReportCodeGuard.Check(xml, existing, ReportCodeLevel.Sql).ToArray();

            var contents = new[] {
                "<Restriction>1==1</Restriction>", "<AggregateRestriction>1==1</AggregateRestriction>", "<SqlFrom>x</SqlFrom>", "<SqlSelect>x</SqlSelect>",
                "<Elements><ReportElement><GUID>e</GUID><SQL>x</SQL></ReportElement></Elements>",
                "<Restrictions><ReportRestriction><GUID>r</GUID><SQL>x</SQL></ReportRestriction></Restrictions>",
                "<JoinOverrides><JoinOverride><JoinGUID>j</JoinGUID><AdditionalClause>x</AdditionalClause></JoinOverride></JoinOverrides>",
            };
            foreach (var content in contents)
            {
                Assert.IsEmpty(check(ReportXml(both, Model("s1", content))), content);
                Assert.IsNotEmpty(check(ReportXml(both, Model("s2", content))), content);
                //Reference by the GUID of the repository source, unknown reference
                Assert.IsNotEmpty(check(ReportXml(both, Model(linq, content))), content);
                Assert.IsNotEmpty(check(ReportXml(both, Model("unknown", content))), content);
            }

            //The flag written in the report does not hide the one of the repository
            StringAssert.Contains(check(ReportXml(Source("s2", linq, "<IsNoSQL>false</IsNoSQL>"), Model("s2")))[0], "Scripts level");
            Assert.IsNotEmpty(check(ReportXml(Source("s2", "", "<IsNoSQL>true</IsNoSQL>"), Model("s2"))));
            Assert.IsEmpty(check(ReportXml(Source("s2", ""), Model("s2"))));

            //Join of the source
            var join = "<MetaData><Joins><MetaJoin><GUID>j</GUID><Clause>a equals b</Clause></MetaJoin></Joins></MetaData>";
            Assert.IsEmpty(check(ReportXml(Source("s1", sql, join), "")));
            Assert.IsNotEmpty(check(ReportXml(Source("s2", linq, join), "")));

            //A saved LINQ model is accepted as is, a SQL model changed to a LINQ model is not
            Assert.IsEmpty(check(ReportXml(both, Model("s2")), ReportXml(both, Model("s2"))));
            Assert.IsNotEmpty(check(ReportXml(both, Model("s2")), ReportXml(both, Model("s1"))));

            //A sub-model has its own source
            var sub = "<LINQSubModels>" + Model("s1") + "</LINQSubModels>";
            Assert.IsEmpty(check(ReportXml(both, Model("s2", sub))));
            Assert.IsEmpty(ReportCodeGuard.Check(ReportXml(both, Model("s2")), null, ReportCodeLevel.Scripts));
        }

        [TestMethod]
        public void SamplesOfLinqReportsAreAcceptedAsSaved()
        {
            foreach (var path in Directory.GetFiles(Path.Combine(_repository.ReportsFolder, "Samples", "02-LINQ"), "*.srex"))
            {
                var xml = File.ReadAllText(path);
                Assert.IsEmpty(ReportCodeGuard.Check(xml, xml, ReportCodeLevel.Metadata), path);
            }
        }

        static string View(string template, string name, string value) => $"<ReportView><GUID>v</GUID><Name>view</Name><TemplateName>{template}</TemplateName><Parameters><Parameter><Name>{name}</Name><Value>{value}</Value></Parameter></Parameters></ReportView>";

        [TestMethod]
        public void ParametersAreCheckedForAnyTemplateName()
        {
            foreach (var template in new[] { "Report", "Report HTML", "Report HTM HTMLL HTML", "Unknown", "report", "" })
            {
                Assert.IsNotEmpty(ReportCodeGuard.Check(ReportXml("", "", View(template, "additional_js", "alert(1)")), null, ReportCodeLevel.Metadata), template);
                Assert.IsEmpty(ReportCodeGuard.Check(ReportXml("", "", View(template, "report_summary", "A text")), null, ReportCodeLevel.Metadata), template);
            }
            Assert.IsNotEmpty(ReportCodeGuard.Check(ReportXml("", "", View("Chart JS HTML", "chartjs_line_tension", "alert(1)")), null, ReportCodeLevel.Metadata));
        }

        [TestMethod]
        public void PlainValueHasNoComment()
        {
            foreach (var value in new[] { "", "0.4", "10,20,-5", "a/b", "2 * 3", "50%", "#fff", "a\r\nb" }) Assert.IsTrue(ReportCodeGuard.IsPlainValue(value), value);
            foreach (var value in new[] { "0,/*", "*/", "0 // x", "a\r\n/*", "/*\r\nb", "/**/" }) Assert.IsFalse(ReportCodeGuard.IsPlainValue(value), value);
            Assert.IsNotEmpty(ReportCodeGuard.Check(ReportXml("", "", View("Chart JS", "chartjs_yaxis_min", "0,/*")), null, ReportCodeLevel.Metadata));
            Assert.IsEmpty(ReportCodeGuard.Check(ReportXml("", "", View("Chart JS", "chartjs_yaxis_min", "0")), null, ReportCodeLevel.Metadata));

            var encoded = Helper.ToJS("*/ alert(1) // 01/02/2026");
            Assert.DoesNotContain("*/", encoded);
            Assert.DoesNotContain("//", encoded);
            //Same text for JavaScript
            Assert.AreEqual("*/ alert(1) // 01/02/2026", JsonSerializer.Deserialize<string>("\"" + encoded + "\""));
        }

        [TestMethod]
        public void FileIsFoundWithItsExactName()
        {
            var folder = Path.Combine(FileHelper.TempPath, "seal_exact_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var path = Path.Combine(folder, "A long report name.srex");
                File.WriteAllText(path, "x");
                Assert.IsTrue(FileHelper.ExistsWithExactName(path));
                Assert.AreEqual(OperatingSystem.IsWindows(), FileHelper.ExistsWithExactName(Path.Combine(folder, "a LONG report name.srex")));
                foreach (var name in new[] { "A long report name.srex.", "A long report name.srex ", "A long report name.srex::$DATA", "ALONGR~1.SRE", "*.srex", "A long report name", "" })
                {
                    Assert.IsFalse(FileHelper.ExistsWithExactName(Path.Combine(folder, name)), name);
                }
                Assert.IsFalse(FileHelper.ExistsWithExactName(null));
                Assert.IsFalse(FileHelper.ExistsWithExactName(folder));
            }
            finally { Directory.Delete(folder, true); }
        }

        [TestMethod]
        public void SqlSavedInADataSourceIsChecked()
        {
            var folder = Path.Combine(_repository.RepositoryPath, "Settings", "AI", "Scripts");
            foreach (var name in new[] { "datasource_add_table", "datasource_add_column", "datasource_set_column_sql", "datasource_apply_join" })
            {
                var script = File.ReadAllText(Path.Combine(folder, name + ".cshtml"));
                var check = script.IndexOf("tool.CheckSql(", StringComparison.Ordinal);
                Assert.IsGreaterThan(0, check, name);
                Assert.IsLessThan(script.IndexOf("source.SaveToFile()", StringComparison.Ordinal), check, name);
            }
            var user = new SecurityUser(new SealSecurity()) { CheckSql = (sql, isStatement) => SqlGuard.Check(sql, isStatement) };
            var tool = new AIToolConfiguration() { Name = "test", CurrentToolCall = new AIToolCall() { Name = "test", SecurityContext = user } };
            Assert.IsNull(tool.CheckSql("a + b", false));
            Assert.IsNull(tool.CheckSql(null, false));
            Assert.IsNotNull(tool.CheckSql("a; delete from t", false));
            Assert.IsNotNull(tool.CheckSql("SELECT 1 AS a) x; CREATE TABLE p(a int); SELECT * FROM (SELECT 1 AS a"));
            Assert.IsNotNull(tool.CheckSql("a + b"));
        }
    }
}
