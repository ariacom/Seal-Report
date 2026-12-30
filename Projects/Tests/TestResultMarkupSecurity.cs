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
    /// Values of the database written in the result, relative folder paths, output folder of the AI tool and parameters of the renderers
    /// </summary>
    [TestClass]
    public class TestResultMarkupSecurity
    {
        const string Markup = "<img src=x title=sealmark>";
        static Repository _repository;

        [ClassInitialize]
        public static void Init(TestContext context)
        {
            _repository = Repository.Create();
        }

        static SecurityUser newUser(string name, string folderPath = "\\", FolderRight right = FolderRight.Edit)
        {
            var group = new SecurityGroup() { Name = "Test", GUID = Guid.NewGuid().ToString(), PersFolderRight = PersonalFolderRight.Reports };
            group.Folders.Add(new SecurityFolder() { Path = folderPath, FolderRight = right, UseSubFolders = true });
            var user = new SecurityUser(_repository.Security) { WebUserName = name, Name = name };
            user.SecurityGroups.Add(group);
            return user;
        }

        static ReportElement addElement(ReportModel model, string column, PivotPosition position, string sql = null)
        {
            var metaColumn = model.Source.MetaData.Tables.SelectMany(i => i.Columns).First(i => i.Name == column);
            var element = ReportElement.Create();
            element.Source = model.Source;
            element.Report = model.Report;
            element.Model = model;
            element.MetaColumnGUID = metaColumn.GUID;
            element.MetaColumn = metaColumn;
            element.Name = metaColumn.Name;
            element.PivotPosition = position;
            element.SetDefaults();
            if (sql != null) element.SQL = sql;
            model.Elements.Add(element);
            return element;
        }

        static Report newReport()
        {
            var report = Report.Create(Repository.Create());
            report.FilePath = Path.Combine(Path.GetTempPath(), $"seal_test_markup_{Guid.NewGuid():N}.srex");
            report.Models[0].SourceGUID = report.Sources.First(i => i.Name.StartsWith("Northwind")).GUID;
            return report;
        }

        static string render(Report report, string expectedError = null)
        {
            report.SkipExternalViewer = true;
            report.CurrentViewGUID = report.ViewGUID;
            var execution = new ReportExecution() { Report = report };
            execution.Execute();
            while (report.IsExecuting) Thread.Sleep(50);
            if (expectedError == null) Assert.IsFalse(report.HasErrors, report.ExecutionErrors);
            else StringAssert.Contains(report.ExecutionErrors, expectedError);
            report.Status = ReportStatus.Executed;
            execution.RenderHTMLDisplay();
            try { return File.ReadAllText(report.HTMLDisplayFilePath); }
            finally { File.Delete(report.HTMLDisplayFilePath); }
        }

        [TestMethod]
        public void ValuesOfTheDatabaseInTheResult()
        {
            var report = newReport();
            var model = report.Models[0];
            addElement(model, "Customers.Country", PivotPosition.Page, $"'{Markup}' || Customers.Country");
            addElement(model, "Customers.CompanyName", PivotPosition.Row, $"'{Markup}' || Customers.CompanyName");
            foreach (var view in report.AllViews)
            {
                view.InitParameters(false);
                //Client pagination: the navigation menu is an attribute of the cell
                foreach (var parameter in view.Parameters.Where(i => i.Name == "serverpagination_enabled")) parameter.Value = "False";
            }
            var html = render(report);
            Assert.IsGreaterThan(1, model.Pages.Count);
            Assert.DoesNotContain(Markup, html, "value of the database rendered as HTML");

            //Menu of the pages
            var menu = Regex.Matches(html, "<a class=\"nav-link [^>]*>(.*?)</a>").Select(i => i.Groups[1].Value).ToList();
            Assert.IsTrue(menu.Any(i => i.Contains("sealmark") && i.StartsWith("&lt;img")), string.Join("\n", menu.Take(3)));

            //The browser decodes the attribute, then the menu is set as HTML: the value must still be a text
            var navigations = Regex.Matches(html, " navigation=\"([^\"]*)\"").Select(i => System.Net.WebUtility.HtmlDecode(i.Groups[1].Value)).Where(i => i.Contains("sealmark")).ToList();
            Assert.IsNotEmpty(navigations, "no navigation with the value");
            foreach (var navigation in navigations)
            {
                StringAssert.StartsWith(navigation, "<li nav='");
                Assert.DoesNotContain("<img", navigation);
            }
        }

        [TestMethod]
        public void NamesInTheEChartsTooltips()
        {
            //The HTML of these tooltips is built by the view
            var text = File.ReadAllText(Path.Combine(_repository.ViewsFolder, "ChartEcharts.cshtml"));
            Assert.IsFalse(Regex.IsMatch(text, @"(?<!encodeHTML\()(p\.name|\bl) \+ '"), "name written without encoding");
        }

        [TestMethod]
        [DataRow("'0}]};sealmark();//'", null)]
        [DataRow("'NaN'", null)]
        [DataRow("'12.5'", "12.5")]
        [DataRow("42.25", "42.25")]
        public void GaugeAcceptsOnlyNumbers(string sql, string expected)
        {
            var report = newReport();
            var model = report.Models[0];
            addElement(model, "Customers.Country", PivotPosition.Row, sql);
            var modelView = report.AllViews.First(i => i.TemplateName == ReportViewTemplate.ModelName);
            var container = modelView.Views.First();
            report.AddChildView(container, "Gauge");
            var html = render(report, expected == null ? "No numeric value in the result table of the model." : null);
            if (expected == null)
            {
                Assert.DoesNotContain("type: 'gauge'", html);
            }
            else
            {
                StringAssert.Contains(html, $"data: [{{ value: {expected}, name:");
                StringAssert.Contains(html, $"max: {expected},");
            }
        }

        [TestMethod]
        [DataRow("NULL")]
        [DataRow("''")]
        public void GaugeWithoutValue(string sql)
        {
            var report = newReport();
            var model = report.Models[0];
            addElement(model, "Customers.Country", PivotPosition.Row, sql);
            var modelView = report.AllViews.First(i => i.TemplateName == ReportViewTemplate.ModelName);
            report.AddChildView(modelView.Views.First(), "Gauge");
            var html = render(report, null);
            StringAssert.Contains(html, "type: 'gauge'");
            StringAssert.Contains(html, "data: []");
            StringAssert.Contains(html, "max: 100,");
        }

        [TestMethod]
        [DataRow("True")]
        [DataRow("False")]
        public void LabelOfTheSubTotals(string serverPagination)
        {
            var report = newReport();
            var model = report.Models[0];
            addElement(model, "Customers.Country", PivotPosition.Row).ShowSubTotals = true;
            addElement(model, "Customers.CompanyName", PivotPosition.Row);
            addElement(model, "Orders.Freight", PivotPosition.Data);
            model.SubTotalLabel = Markup;
            foreach (var view in report.AllViews)
            {
                view.InitParameters(false);
                foreach (var parameter in view.Parameters.Where(i => i.Name == "serverpagination_enabled")) parameter.Value = serverPagination;
            }
            var html = render(report);
            Assert.DoesNotContain(Markup, html);
            var labels = model.Pages.SelectMany(i => i.DataTable.Lines).Where(i => i[0].IsSubTotal).Select(i => i[0]).ToList();
            Assert.IsNotEmpty(labels);
            foreach (var label in labels)
            {
                Assert.AreEqual("&lt;img src=x title=sealmark&gt;", label.HTMLValue);
                //Text of the other formats
                Assert.AreEqual(Markup, label.DisplayValue);
            }
        }

        [TestMethod]
        public void FieldsOfTheServerPagination()
        {
            var report = newReport();
            var model = report.Models[0];
            addElement(model, "Customers.CompanyName", PivotPosition.Row).CssStyleEl = "color:red\">" + Markup;
            addElement(model, "Customers.Country", PivotPosition.Row).CssClassEl = "a\">" + Markup + "§b";
            render(report);
            var view = report.AllViews.First(i => i.TemplateName == ReportViewTemplate.DataTableName);
            var table = model.Pages[0].DataTable;
            var json = table.GetLoadTableData(view, "1§§§10§0");
            //DataTables writes the complete text as HTML in the cell
            var cells = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("aaData")[0].EnumerateArray().Select(i => i.GetString()).ToList();
            Assert.HasCount(2, cells);
            foreach (var cell in cells) Assert.DoesNotContain("<img", cell);
            Assert.AreEqual("color:red\">" + Markup, System.Net.WebUtility.HtmlDecode(cells[0].Split('§')[3]));
            Assert.HasCount(7, cells[1].Split('§'));
            Assert.AreEqual("a\">" + Markup + "§b", System.Net.WebUtility.HtmlDecode(cells[1].Split('§')[4]));
        }

        [TestMethod]
        public void FolderDefinedInTheSecurity()
        {
            var sep = Path.DirectorySeparatorChar;
            var security = new SealSecurity() { Repository = _repository };
            var group = new SecurityGroup() { Name = "Test" };
            group.Folders.Add(new SecurityFolder() { Path = @"\Sales", FolderRight = FolderRight.Edit });
            group.Folders.Add(new SecurityFolder() { Path = @"\Sales\Sub\Secret", FolderRight = FolderRight.None });
            group.RepositoryFolders.Add(new SecurityRepositoryFolder() { Path = @"\Special\Data" });
            security.Groups.Add(group);
            var user = new SecurityGroup() { Name = "Provider" };
            user.Folders.Add(new SecurityFolder() { Path = @"\Provider\Secret" });

            bool defined(string path, params SecurityGroup[] others) => security.HasFolderDefinedIn(new SWIFolder() { path = path.Replace('\\', sep) }, others);
            foreach (var path in new[] { @"\", @"\Sales", @"\Sales\Sub", @"\Sales\Sub\Secret", @"~\Special", @"~\Special\Data" }) Assert.IsTrue(defined(path), path);
            foreach (var path in new[] { @"\Sales\Su", @"\Sales\Sub2", @"\Sales\Sub\Secret\x", @"\Special", @"~\Sales", @":\Sales", ":", @"\Provider" }) Assert.IsFalse(defined(path), path);
            Assert.IsTrue(defined(@"\Provider", user));
            if (OperatingSystem.IsWindows()) Assert.IsTrue(defined(@"\sales\SUB"));
        }

        [TestMethod]
        public void ImpactOfAColumnGivesOnlyTheReportsOfTheUser()
        {
            var tool = _repository.AIConfiguration.AITools.First(i => i.Name == "datasource_find_usage");
            var user = newUser("test_usage_" + Guid.NewGuid().ToString("N"), "\\Samples");
            user.SecurityGroups[0].ReportCodeLevel = ReportCodeLevel.Scripts;
            user.SecurityGroups[0].RepositoryFolders.Add(new SecurityRepositoryFolder() { Path = "\\Sources", FolderRight = RepositoryFolderRight.ReadWrite, UseSubFolders = true });
            var otherFolder = _repository.GetPersonalFolder(newUser("test_usage_other_" + Guid.NewGuid().ToString("N")));
            File.Copy(Path.Combine(_repository.ReportsFolder, "Samples", "01-Simple list (Products).srex"), Path.Combine(otherFolder, "sealmark.srex"));
            try
            {
                user.SetFolders();
                var result = tool.Execute(new AIToolCall()
                {
                    Name = tool.Name,
                    SecurityContext = user,
                    Arguments = System.Text.Json.JsonSerializer.Serialize(new { datasource_guid = _repository.Sources.First(i => i.Name.StartsWith("Northwind")).GUID, table_name = "Products" })
                });
                StringAssert.Contains(result, "01-Simple list (Products).srex");
                Assert.DoesNotContain("sealmark", result);
                Assert.DoesNotContain(@"Reports\System", result);
                StringAssert.Contains(result, "their names are not given");
            }
            finally
            {
                Directory.Delete(otherFolder, true);
                Directory.Delete(_repository.GetPersonalFolder(user), true);
            }
        }

        [TestMethod]
        public void PersonalFolderOfAUserStartingWithTheSameName()
        {
            var sep = Path.DirectorySeparatorChar;
            var name = "test_prefix_" + Guid.NewGuid().ToString("N");
            var user = newUser(name);
            var folder = _repository.GetPersonalFolder(user);
            var otherFolder = _repository.GetPersonalFolder(newUser(name + "2"));
            Directory.CreateDirectory(Path.Combine(otherFolder, "_Schedules"));
            try
            {
                foreach (var path in new[] { ":2", $":2{sep}_Schedules", $":2{sep}x", "~Logs", $"~2{sep}x", "System", $"System{sep}Tests" })
                {
                    Assert.Throws<Exception>(() => user.GetFolder(path), path);
                    Assert.IsFalse(SWIFolder.IsCanonicalPath(path), path);
                }
                //Never outside the root folder
                Assert.AreEqual(folder + sep + "2" + sep + "secret.txt", user.GetFullPath($":2{sep}secret.txt"));
                Assert.AreEqual(folder + sep + "2.txt", user.GetFullPath(":2.txt"));
                Assert.AreEqual(_repository.ReportsFolder + sep + "2", user.GetFullPath("2"));

                //Valid paths
                Assert.AreEqual(folder, user.GetFullPath(":"));
                Assert.AreEqual(folder + sep + "x", user.GetFullPath($":{sep}x"));
                Assert.AreEqual((int)FolderRight.Edit, user.GetFolder(":").right);
                Assert.AreEqual((int)FolderRight.Edit, user.GetFolder($":{sep}x").right);
                Assert.AreEqual((int)FolderRight.Edit, user.GetFolder(sep.ToString()).right);

                user.SetFolders();
                Assert.IsTrue(user.HasFolderRight(folder, (int)FolderRight.Edit));
                Assert.IsFalse(user.HasFolderRight(otherFolder, (int)FolderRight.Execute));
            }
            finally
            {
                Directory.Delete(otherFolder, true);
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void OutputToolRefusesAFolderWithoutRight()
        {
            var tool = _repository.AIConfiguration.AITools.First(i => i.Name == "report_configure_output");
            var user = newUser("test_output_" + Guid.NewGuid().ToString("N"), "\\Samples");
            user.SetFolders();
            var folder = _repository.GetPersonalFolder(user);
            var reportPath = Path.Combine(folder, "output.srex");
            File.Copy(Path.Combine(_repository.ReportsFolder, "Samples", "01-Simple list (Products).srex"), reportPath);
            try
            {
                string configure(string folderPath) => tool.Execute(new AIToolCall()
                {
                    Name = tool.Name,
                    SecurityContext = user,
                    Arguments = System.Text.Json.JsonSerializer.Serialize(new { path = Path.Combine("Personal", "output.srex"), folder_path = folderPath, file_name = "out", output_format = "HTML" })
                });
                var before = File.ReadAllText(reportPath);
                foreach (var folderPath in new[] { @"Reports\System", "Reports/System", "Reports", @"Reports\.\System", @"Personal\_Schedules", @"Personal\.\_Schedules" })
                {
                    var result = configure(folderPath);
                    StringAssert.StartsWith(result, "Error:", $"'{folderPath}' accepted: {result}");
                }
                Assert.AreEqual(before, File.ReadAllText(reportPath));
                foreach (var folderPath in new[] { @"Reports\Samples", @"Personal\Results", "Personal" })
                {
                    var result = configure(folderPath);
                    Assert.IsFalse(result.StartsWith("Error:"), $"'{folderPath}' refused: {result}");
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void LogToolReadsOnlyTheDailyLogs()
        {
            var tool = _repository.AIConfiguration.AITools.First(i => i.Name == "log_read");
            string read(string type, string date) => tool.Execute(new AIToolCall()
            {
                Name = tool.Name,
                SecurityContext = newUser("test_log"),
                Arguments = System.Text.Json.JsonSerializer.Serialize(new { type, date })
            });
            //File having the name of a log outside the logs folder
            var folder = Path.Combine(Path.GetTempPath(), "seal_test_log_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "events_2001_02_03.txt"), "sealmark");
            try
            {
                var outside = Path.Combine(folder, "events");
                foreach (var type in new[] { outside, Path.GetRelativePath(_repository.LogsFolder, outside), "../events", "other", "", null })
                {
                    var result = read(type, "2001-02-03");
                    StringAssert.StartsWith(result, "Error:", $"'{type}' accepted: {result}");
                    Assert.DoesNotContain("sealmark", result);
                }
                foreach (var type in new[] { "events", "executions", "schedules", "Events" })
                    Assert.AreEqual($"No log file found: {type.ToLower()}_2001_02_03.txt", read(type, "2001-02-03"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        [DataRow("Excel", "header_logo_file", @"\\server\share\a.png", false)]
        [DataRow("Excel", "header_logo_file", "//server/share/a.png", false)]
        [DataRow("Excel", "header_logo_file", @"C:\Temp\a.png", false)]
        [DataRow("Excel", "header_logo_file", "/etc/a.png", false)]
        [DataRow("Excel", "header_logo_file", @"..\..\a.png", false)]
        [DataRow("Excel", "header_logo_file", "logo.png", true)]
        [DataRow("Excel", "header_logo_file", @"clients\logo..v2.png", true)]
        [DataRow("HTML2PDF", "header_template", "<script>1</script>", false)]
        [DataRow("HTML2PDF", "footer_template", "<img src=x onerror=1>", false)]
        [DataRow("HTML2PDF", "footer_template", "<div style='font-size:8px'><span class='pageNumber'></span></div>", true)]
        public void ParametersOfTheRenderers(string renderer, string name, string value, bool expected)
        {
            var report = Report.Create(Repository.Create());
            var view = report.Views[0];
            view.InitParameters(false);
            Seal.Renderer.RootRenderer target = renderer == "Excel" ? view.ExcelRenderer : view.HTML2PDFRenderer;
            target.InitParameters(false);
            target.Parameters.First(i => i.Name == name).Value = value;
            var xml = report.GetXml();
            StringAssert.Contains(xml, $"<Name>{name}</Name>");

            var messages = ReportCodeGuard.Check(xml, null, ReportCodeLevel.Sql);
            Assert.HasCount(expected ? 0 : 1, messages, string.Join("\n", messages));
            if (!expected) StringAssert.Contains(messages[0], $"parameter '{name}'");
            //Already in the report, or written by an author having the level
            Assert.IsEmpty(ReportCodeGuard.Check(xml, xml, ReportCodeLevel.Metadata));
            Assert.IsEmpty(ReportCodeGuard.Check(xml, null, ReportCodeLevel.Scripts));
        }
    }
}
