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
using System.Text.RegularExpressions;
using System.Threading;

namespace Test
{
    /// <summary>
    /// Values written in the scripts of the charts, message of a list, name of the files managed by the AI tool and right to read the definition of a report
    /// </summary>
    [TestClass]
    public class TestChartAndDefinitionSecurity
    {
        const string SerieName = "x']||(window.sealmark=1)||['";
        const string AxisMarkup = @" \x3cimg title=sealmark\x3e";
        static Repository _repository;

        [ClassInitialize]
        public static void Init(TestContext context)
        {
            _repository = Repository.Create();
        }

        static Report newChartReport(string template, string serie, string mappingParameter)
        {
            var path = Path.Combine(Path.GetTempPath(), $"seal_test_chart_{Guid.NewGuid():N}.srex");
            var parameters = mappingParameter != null ? $"<Parameter><Name>{mappingParameter}</Name><Value>'Germany':'green'</Value></Parameter>" : "";
            File.WriteAllText(path, $@"<?xml version=""1.0"" encoding=""utf-8""?><Report><GUID>r1</GUID><ViewGUID>v1</ViewGUID>
<Sources><ReportSource><GUID>s1</GUID><Name>N</Name><ConnectionGUID>1</ConnectionGUID><MetaData /><MetaSourceGUID>52833575-11ae-4b7d-8b5e-0f9b29d1267a</MetaSourceGUID></ReportSource></Sources>
<Models><ReportModel><GUID>m1</GUID><Name>Model</Name><SourceGUID>s1</SourceGUID><Elements>
<ReportElement><GUID>e0</GUID><Name>Customers.CompanyName</Name><SQL>Customers.CompanyName || '{AxisMarkup}'</SQL><PivotPosition>Row</PivotPosition><SerieDefinition>Axis</SerieDefinition><MetaColumnGUID>86d0b9e4-beb4-40bd-adae-c865e6b17d9b</MetaColumnGUID></ReportElement>
<ReportElement><GUID>e1</GUID><Name>Amount</Name><PivotPosition>Data</PivotPosition><DisplayName>{SerieName}</DisplayName>{serie}<MetaColumnGUID>067548ce-bc83-48b8-8212-aa359bd12f9b</MetaColumnGUID></ReportElement>
</Elements></ReportModel></Models>
<Views><ReportView><GUID>v1</GUID><Name>View</Name><Views><ReportView><GUID>v2</GUID><Name>Model</Name><Views><ReportView><GUID>v3</GUID><Name>Container</Name><Views>
<ReportView><GUID>v4</GUID><Name>Chart</Name><TemplateName>{template}</TemplateName><Parameters>{parameters}</Parameters><SortOrder>1</SortOrder></ReportView>
</Views><TemplateName>Container</TemplateName><SortOrder>1</SortOrder></ReportView></Views><TemplateName>Model</TemplateName><ModelGUID>m1</ModelGUID><SortOrder>1</SortOrder></ReportView></Views><TemplateName>Report</TemplateName><SortOrder>1</SortOrder></ReportView></Views></Report>");
            try { return Report.LoadFromFile(path, Repository.Create()); }
            finally { File.Delete(path); }
        }

        [TestMethod]
        [DataRow("Chart JS", "<ChartJSSerie>Line</ChartJSSerie>", "chartjs_color_mappings")]
        [DataRow("Chart Plotly", "<PlotlySerie>Bar</PlotlySerie>", "plotly_color_mappings")]
        [DataRow("Chart Echarts", "<EChartsSerie>Bar</EChartsSerie>", null)]
        public void ValuesInTheScriptOfAChart(string template, string serie, string mappingParameter)
        {
            var report = newChartReport(template, serie, mappingParameter);
            report.SkipExternalViewer = true;
            report.CurrentViewGUID = report.ViewGUID;
            var execution = new ReportExecution() { Report = report };
            execution.Execute();
            while (report.IsExecuting) Thread.Sleep(50);
            Assert.IsFalse(report.HasErrors, report.ExecutionErrors);
            report.Status = ReportStatus.Executed;
            execution.RenderHTMLDisplay();
            string html;
            try { html = File.ReadAllText(report.HTMLDisplayFilePath); }
            finally { File.Delete(report.HTMLDisplayFilePath); }

            //Name of the serie: always encoded in the script
            Assert.DoesNotContain(SerieName, html);
            if (mappingParameter != null) StringAssert.Contains(html, "colorMappings['" + Helper.ToJS(SerieName) + "']");

            //Navigation links: the string read by the script is the menu with the value as a text
            var navigations = Regex.Match(html, @"navigations\s*[:=]\s*\[(.*?)\][,;]\s*\r?\n").Groups[1].Value;
            StringAssert.Contains(navigations, "sealmark");
            foreach (var navigation in System.Text.Json.JsonSerializer.Deserialize<string[]>("[" + navigations + "]"))
            {
                StringAssert.StartsWith(navigation, "<li nav='");
                StringAssert.Contains(navigation, AxisMarkup.Trim());
                Assert.DoesNotContain("<img", navigation);
            }
        }

        [TestMethod]
        public void MessageOfAListIsEncoded()
        {
            var report = Report.LoadFromFile(Path.Combine(_repository.ReportsFolder, "Search - Orders.srex"), _repository);
            report.CurrentViewGUID = report.ViewGUID;
            var restrictions = report.Models.SelectMany(i => i.Restrictions).Where(i => i.Prompt != PromptType.None && i.IsEnumRE).ToList();
            Assert.IsNotEmpty(restrictions);
            var messages = restrictions.Select(i => i.EnumRE).Distinct().ToDictionary(i => i, i => i.Message);
            try
            {
                foreach (var item in messages.Keys) item.Message = "a\" data-test=\"b";
                report.InitForExecution();
                var execution = new ReportExecution() { Report = report };
                execution.RenderHTMLDisplayForViewer();
                var html = File.ReadAllText(report.HTMLDisplayFilePath);
                StringAssert.Contains(html, "message=\"a&quot; data-test=&quot;b\"");
                Assert.DoesNotContain("a\" data-test=\"b", html);
            }
            finally
            {
                foreach (var item in messages) item.Key.Message = item.Value;
            }
        }

        static SecurityUser newUser(FolderRight right, bool download)
        {
            var group = new SecurityGroup() { Name = "Test", GUID = Guid.NewGuid().ToString(), PersFolderRight = PersonalFolderRight.Reports, ReportCodeLevel = ReportCodeLevel.Metadata };
            group.Folders.Add(new SecurityFolder() { Path = "\\", FolderRight = right, UseSubFolders = true, AllowReportDownload = download });
            var name = "test_def_" + Guid.NewGuid().ToString("N");
            var user = new SecurityUser(_repository.Security) { WebUserName = name, Name = name };
            user.SecurityGroups.Add(group);
            Directory.CreateDirectory(_repository.GetPersonalFolder(user));
            user.SetFolders();
            return user;
        }

        static string executeTool(string name, SecurityUser user, object arguments)
        {
            var tool = _repository.AIConfiguration.AITools.First(i => i.Name == name);
            return tool.Execute(new AIToolCall() { Name = name, SecurityContext = user, Arguments = System.Text.Json.JsonSerializer.Serialize(arguments) });
        }

        [TestMethod]
        public void FileToolRefusesInvalidNames()
        {
            var user = newUser(FolderRight.Execute, true);
            var folder = _repository.GetPersonalFolder(user);
            try
            {
                File.WriteAllText(Path.Combine(folder, "note.txt"), "<Report><DisplayName>@(1+1)</DisplayName></Report>");
                foreach (var action in new[] { "copy", "move", "rename" })
                {
                    //On Windows only: elsewhere ':' is a character as another and no report is created
                    if (OperatingSystem.IsWindows())
                    {
                        foreach (var name in new[] { "x.srex::$DATA", "x.srex:a", "x.srex. ", "x?.srex" })
                            StringAssert.StartsWith(executeTool("file_manage", user, new { action, path = "Personal\\note.txt", destination = "Personal\\" + name }), "Error:", $"{action} {name}");
                    }
                    StringAssert.StartsWith(executeTool("file_manage", user, new { action, path = "Personal\\note.txt", destination = "Personal\\x.srex" }), "Error:", action);
                    StringAssert.StartsWith(executeTool("file_manage", user, new { action, path = "Personal\\note.txt", destination = "Personal\\@x.srex" }), "Error:", action);
                    Assert.IsEmpty(Directory.GetFiles(folder, "*x*.srex"), action);
                }
                //A normal name is still accepted
                StringAssert.StartsWith(executeTool("file_manage", user, new { action = "copy", path = "Personal\\note.txt", destination = "Personal\\note 2.txt" }), "Copied:");
                Assert.IsTrue(File.Exists(Path.Combine(folder, "note 2.txt")));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        [DataRow(FolderRight.Execute, false, false)]
        [DataRow(FolderRight.Schedule, false, false)]
        [DataRow(FolderRight.Execute, true, true)]
        [DataRow(FolderRight.Edit, false, true)]
        [DataRow(FolderRight.None, true, false)]
        public void DefinitionOfAReport(FolderRight right, bool download, bool expected)
        {
            const string path = "Reports\\Search - Orders.srex";
            var user = newUser(right, download);
            var folder = _repository.GetPersonalFolder(user);
            try
            {
                Assert.AreEqual(expected, user.CanReadReportDefinition(_repository.ReportsFolder));
                Assert.AreEqual(expected, !executeTool("report_get_xml", user, new { path }).StartsWith("Error:"), "report_get_xml");
                Assert.AreEqual(expected, !executeTool("file_manage", user, new { action = "copy", path, destination = "Personal\\copy.srex" }).StartsWith("Error:"), "copy");
                Assert.AreEqual(expected, File.Exists(Path.Combine(folder, "copy.srex")));

                //Reports of the personal folder: always editable
                File.Copy(Path.Combine(_repository.ReportsFolder, "Search - Orders.srex"), Path.Combine(folder, "mine.srex"));
                Assert.IsTrue(executeTool("report_get_xml", user, new { path = "Personal\\mine.srex" }).StartsWith("<?xml"));
                //Folder of another user
                Assert.IsFalse(user.CanReadReportDefinition(_repository.PersonalFolder));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void WebCopyOfAReportChecksTheDownloadRight()
        {
            //The Web Server is not referenced by the tests: check of the source
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "SealWebServer", "Controllers"))) dir = dir.Parent;
            Assert.IsNotNull(dir, "SealWebServer source folder not found");
            var source = File.ReadAllText(Path.Combine(dir.FullName, "SealWebServer", "Controllers", "HomeControllerSWI.cs"));
            var action = source.Substring(source.IndexOf("public ActionResult SWIMoveFile("));
            var check = action.IndexOf("if (copy && file.isreport && !file.isshortcut && (FolderRight)file.right != FolderRight.Edit && !file.reportdownload) throw");
            Assert.IsTrue(check > 0 && check < action.IndexOf("Report.LoadFromFile("));
        }
    }
}
