//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Seal.AI;
using Seal.Helpers;
using Seal.Model;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Test
{
    /// <summary>
    /// Names and values of a report inserted in a generated SQL or C# text: they must stay in their literal. The scripts are never executed here.
    /// </summary>
    [TestClass]
    public class TestGeneratedCodeInjection
    {
        const string Marker = "PROBE_MARKER";

        //True if the marker is used as code (an identifier) in a C# expression
        static bool IsCode(string expression)
        {
            return CSharpSyntaxTree.ParseText("var x = " + expression + ";").GetRoot().DescendantTokens().Any(i => i.IsKind(SyntaxKind.IdentifierToken) && i.ValueText.Contains(Marker));
        }

        //SQL without its string literals
        static string WithoutLiterals(string sql) => Regex.Replace(sql, "'(?:[^']|'')*'", "''");

        [TestMethod]
        [DataRow("Country", "\"Country\"")]
        [DataRow("a.b c", "\"a.b c\"")]
        [DataRow("a\"b", "\"a\\\"b\"")]
        [DataRow("a\\", "\"a\\\\\"")]
        [DataRow(null, "\"\"")]
        public void QuoteCSharp(string input, string expected)
        {
            Assert.AreEqual(expected, Helper.QuoteCSharp(input));
        }

        [TestMethod]
        public void QuoteCSharpKeepsTheText()
        {
            foreach (var text in new[] { "\\\"+" + Marker + "+\\\"", "\"+" + Marker + "+\"", "a\r\n" + Marker + "\n", "\\", "\\\\\"", "{0}@\u2028\u0085\u00e9" })
            {
                var literal = (LiteralExpressionSyntax)SyntaxFactory.ParseExpression(Helper.QuoteCSharp(text));
                Assert.IsFalse(literal.ContainsDiagnostics);
                Assert.AreEqual(text, literal.Token.ValueText);
            }
        }

        [TestMethod]
        public void ElementNameStaysInTheLinqLiteral()
        {
            var repository = Repository.Create();
            var path = Path.Combine(repository.ReportsFolder, "Samples", "02-LINQ", "200-LINQ Source - Excel and CSV Sources.srex");
            var doc = XDocument.Load(path);
            foreach (var name in new[] { "Country\\\"+" + Marker + "+\\\"", "Country\"+" + Marker + "+\"", "Country\\\"]);\n" + Marker + "();//" })
            {
                foreach (var element in doc.Descendants("ReportElement").Concat(doc.Descendants("ReportRestriction")))
                {
                    element.Element("Name")?.Remove();
                    element.Add(new XElement("Name", name));
                }
                var tempPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".srex");
                try
                {
                    doc.Save(tempPath);
                    var report = Report.LoadFromFile(tempPath, repository, false);
                    foreach (var model in report.Models)
                    {
                        model.BuildQuery();
                        StringAssert.Contains(model.LINQSelect, Marker);
                        Assert.IsFalse(IsCode(model.LINQSelect), model.LINQSelect);
                    }
                }
                finally { File.Delete(tempPath); }
            }
        }

        [TestMethod]
        public void ValueWithTheReferenceOfAnotherRestrictionStaysAText()
        {
            foreach (var keyword in new[] { "[{0}]", "{{CommonRestriction_{1}}}", "{{CommonValue_{1}}}" })
            {
                var report = Report.Create(Repository.Create());
                var source = report.Sources.FirstOrDefault(i => i.Name.StartsWith("Northwind"));
                var table = source.AddTable(true);
                table.DynamicColumns = true;
                table.Name = "products";
                table.Refresh();
                var model = report.Models[0];
                model.SourceGUID = source.GUID;
                var column = table.Columns.First(i => i.Type == ColumnType.Text);

                ReportRestriction restriction(string value)
                {
                    var result = ReportRestriction.CreateReportRestriction();
                    result.Source = source;
                    result.Report = report;
                    result.Model = model;
                    result.MetaColumnGUID = column.GUID;
                    result.Name = column.Name;
                    result.Operator = Operator.Equal;
                    result.Value1 = value;
                    model.Restrictions.Add(result);
                    return result;
                }
                var second = restriction(" OR " + Marker + "=1 -- ");
                var first = restriction("a" + string.Format(keyword, second.GUID, "test") + "b");
                //The reference of the common restriction is in the query of the model
                var common = ReportRestriction.CreateReportRestriction();
                common.Name = "test";
                common.TypeRe = ColumnType.Text;
                common.Operator = Operator.Equal;
                common.Value1 = " OR " + Marker + "=1 -- ";
                model.CommonRestrictions.Add(common);
                model.Restriction = $"[{first.GUID}] AND [{second.GUID}]";
                if (keyword.StartsWith("{{")) model.SqlFrom = "FROM products WHERE {CommonRestriction_test} AND {CommonValue_test} AND";
                var element = ReportElement.Create();
                element.Source = source;
                element.Report = report;
                element.Model = model;
                element.MetaColumnGUID = column.GUID;
                element.Name = column.Name;
                model.Elements.Add(element);

                model.BuildQuery();
                Assert.IsTrue(string.IsNullOrEmpty(model.ExecutionError), model.ExecutionError);
                StringAssert.Contains(model.Sql, Marker);
                Assert.DoesNotContain(Marker, WithoutLiterals(model.Sql), model.Sql);
            }
        }

        [TestMethod]
        public void KeywordsOfAValueAreNeutralized()
        {
            foreach (var keyword in new[] { "{CommonRestriction_a}", "{CommonValue_a}", "{EnumFilter}", "{EnumValues_a}" }) Assert.AreEqual("x{ " + keyword.Substring(1), Helper.NeutralizeKeywords("x" + keyword));
            foreach (var text in new[] { null, "", "a{b}", "it's" }) Assert.AreEqual(text, Helper.NeutralizeKeywords(text));
        }

        [TestMethod]
        public void FileToolReadsTheFileAsTheLoader()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var content = Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"hz-gb-2312\"?>\n<Report><GUID>r</GUID><Note><![CDATA[a]]~\n></Note><InitScript>@{ }</InitScript><Note><![CDATA[b]]></Note></Report>");
            var user = new SecurityUser(new SealSecurity());
            var tool = new AIToolConfiguration() { Name = "file_manage", CurrentToolCall = new AIToolCall() { SecurityContext = user } };
            StringAssert.Contains(tool.CheckReportFile(content, "x.srex"), "encoding");
            Assert.IsNull(tool.CheckReportFile(Encoding.UTF8.GetBytes("<Report><GUID>r</GUID></Report>"), "x.srex"));

            var script = File.ReadAllText(Path.Combine(Repository.Create().RepositoryPath, "Settings", "AI", "Scripts", "file_manage.cshtml"));
            StringAssert.Contains(script, "tool.CheckReportFile(File.ReadAllBytes(sourceFull)");
        }

        /// <summary>
        /// The name of a restriction whose column does not exist any more is copied in the restriction expression, inserted in the SQL or the LINQ script.
        /// </summary>
        [TestMethod]
        public void NameOfALostRestrictionIsNotCode()
        {
            var repository = Repository.Create();
            foreach (var sample in new[] { Path.Combine("Samples", "02-Restrictions (Orders).srex"), Path.Combine("Samples", "02-LINQ", "200-LINQ Source - Excel and CSV Sources.srex") })
            {
                foreach (var list in new[] { "Restriction", "AggregateRestriction" })
                {
                    var doc = XDocument.Load(Path.Combine(repository.ReportsFolder, sample));
                    var modelElement = doc.Descendants("ReportModel").First();
                    modelElement.Element(list)?.Remove();
                    modelElement.Element(list + "s")?.Remove();
                    modelElement.Add(new XElement(list, "[l1]"));
                    modelElement.Add(new XElement(list + "s", new XElement("ReportRestriction", new XElement("GUID", "l1"), new XElement("Name", "x] OR " + Marker + "()=1 --\n//\"'"), new XElement("MetaColumnGUID", "unknown"))));
                    var tempPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".srex");
                    try
                    {
                        doc.Save(tempPath);
                        var model = Report.LoadFromFile(tempPath, repository, false).Models[0];
                        var expression = list == "Restriction" ? model.Restriction : model.AggregateRestriction;
                        StringAssert.Matches(expression, new Regex(@"^\[\(Warning\) Restriction lost: [\w .]*\]$"));
                        StringAssert.Contains(expression, Marker);
                    }
                    finally { File.Delete(tempPath); }
                }
            }
        }
    }
}
