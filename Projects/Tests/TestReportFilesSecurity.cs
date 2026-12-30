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

namespace Test
{
    /// <summary>
    /// Only the report files are executed, the password reset does not use the user of the session, and the texts of a report are encoded in the pages
    /// </summary>
    [TestClass]
    public class TestReportFilesSecurity
    {
        static Repository _repository;

        [ClassInitialize]
        public static void Init(TestContext context)
        {
            _repository = Repository.Create();
        }

        static string webServerFile(params string[] path)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "SealWebServer", "Controllers"))) dir = dir.Parent;
            Assert.IsNotNull(dir, "SealWebServer source folder not found");
            return File.ReadAllText(Path.Combine(new[] { dir.FullName, "SealWebServer" }.Concat(path).ToArray()));
        }

        //Source of an action of the Web Interface (the Web Server is not referenced by the tests)
        static string action(string source, string name)
        {
            var match = Regex.Match(source, @"public ActionResult " + name + @"\(.*?(?=\n        (///|public |\[))", RegexOptions.Singleline);
            Assert.IsTrue(match.Success, name);
            return match.Value;
        }

        [TestMethod]
        public void ReportFileExtension()
        {
            foreach (var path in new[] { "a.srex", "a.SREX", "Folder\\a.srex" }) Assert.IsTrue(FileHelper.IsReportFile(path), path);
            foreach (var path in new[] { "a.txt", "a.xml", "a.srex.txt", "a.srex ", "srex", "a.srln", "" }) Assert.IsFalse(FileHelper.IsReportFile(path), path);
            Assert.IsTrue(FileHelper.IsShortcutFile("a.SRLN"));
        }

        [TestMethod]
        public void OtherFileIsNotAReport()
        {
            var user = new SecurityUser(_repository.Security) { WebUserName = "test_report_files", Name = "test_report_files" };
            var folder = _repository.GetPersonalFolder(user);
            var source = Path.Combine(_repository.ReportsFolder, "Samples", "01-Simple list (Products).srex");
            try
            {
                File.Copy(source, Path.Combine(folder, "report.srex"), true);
                File.Copy(source, Path.Combine(folder, "other.txt"), true);

                //Navigation of a user having the rights on the folder
                var devUser = new SecurityUser(_repository.Security) { WebUserName = "dev", ForSchedule = true };
                devUser.Authenticate();
                Assert.IsTrue(devUser.CanExecuteNavigationReport(Path.Combine(_repository.ReportsFolder, "System", "x.srex")));
                Assert.IsFalse(devUser.CanExecuteNavigationReport(Path.Combine(_repository.ReportsFolder, "System", "x.txt")));

                //AI tools
                var writer = new AIReportWriter(new AIToolConfiguration() { CurrentToolCall = new AIToolCall() { Name = "report_execute_get_data", Arguments = "{}", SecurityContext = user } });
                Assert.IsNull(writer.ResolveExistingReportPath("Personal\\report.srex", out string fullPath));
                Assert.AreEqual(Path.Combine(folder, "report.srex"), fullPath);
                Assert.IsNull(writer.ResolveExistingReportPath("Personal\\report", out _));
                StringAssert.StartsWith(writer.ResolveExistingReportPath("Personal\\other.txt", out fullPath), "Error:");
                Assert.IsNull(fullPath);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void AIScriptsReadOnlyReportFiles()
        {
            var folder = Path.Combine(_repository.RepositoryPath, "Settings", "AI", "Scripts");
            foreach (var name in new[] { "feedback_send", "report_configure_output", "report_configure_schedule", "report_configure_view", "report_get_detail", "report_get_xml", "view_get_parameters" })
            {
                var text = File.ReadAllText(Path.Combine(folder, name + ".cshtml"));
                Assert.IsFalse(text.Contains("if (File.Exists(candidate))"), name);
                StringAssert.Contains(text, "FileHelper.IsReportFile(candidate)", name);
            }
        }

        [TestMethod]
        public void WebActionsExecuteOnlyReportFiles()
        {
            var source = webServerFile("Controllers", "HomeControllerSWI.cs");
            foreach (var name in new[] { "SWExecuteReport", "SWExecuteReportToResult" })
            {
                var text = action(source, name);
                var check = text.IndexOf("!FileHelper.IsReportFile(filePath)");
                Assert.IsTrue(check > 0 && check < text.IndexOf("Report.LoadFromFile("), name);
            }
        }

        [TestMethod]
        public void PasswordResetDoesNotUseTheSessionUser()
        {
            var security = new SealSecurity() { Repository = _repository, EnableResetPassword = true };
            //The scripts receive their values in a new user
            security.ResetPasswordScript = "@{ SecurityUser user = Model; if (user.WebUserName != \"bob\" || user.IsAuthenticated) throw new Exception(\"invalid user\"); }";
            security.ExecuteResetPassword("bob", null);
            security.ResetPasswordScript2 = "@{ SecurityUser user = Model; if (user.WebUserName != \"guid\" || user.Token != \"token\" || user.WebPassword != \"password\") throw new Exception(\"invalid values\"); user.WebUserName = \"bob\"; }";
            Assert.AreEqual("bob", security.ExecuteResetPassword2("guid", "token", "password", null));

            var source = webServerFile("Controllers", "HomeControllerSWI.cs");
            foreach (var name in new[] { "SWIResetPassword", "SWIResetPassword2" })
            {
                var text = action(source, name);
                Assert.IsFalse(Regex.IsMatch(text, @"WebUser\.\w+\s*=[^=]"), name);
                StringAssert.Contains(text, "WebUser.Security.Execute" + name.Substring(3), name);
            }
        }

        [TestMethod]
        public void TextsAreEncodedInThePages()
        {
            Assert.IsFalse(webServerFile("wwwroot", "js", "swi-utils.ts").Contains(".html(value.name)"));
            var controller = webServerFile("Controllers", "HomeController.cs");
            StringAssert.Contains(controller, "getExceptionMessage(ex, true)");
            StringAssert.Contains(action(webServerFile("Controllers", "HomeControllerSWI.cs"), "SWViewFile"), "\"sandbox allow-scripts");
        }

        [TestMethod]
        public void NoExportDuringTheExecution()
        {
            //Checked in the lock of the execution, before the generation
            var source = action(webServerFile("Controllers", "HomeController.cs").Replace("\r\n", "\n"), "ViewResult");
            var locked = source.IndexOf("lock (execution)");
            var check = source.IndexOf("if (execution.Report.IsExecuting) throw");
            Assert.IsTrue(locked > 0 && check > locked && source.IndexOf("execution.GenerateResult(") > check);
        }

        [TestMethod]
        public void PlaceHolderOfARestrictionIsEncoded()
        {
            var report = Report.LoadFromFile(Path.Combine(_repository.ReportsFolder, "Search - Orders.srex"), _repository);
            report.CurrentViewGUID = report.ViewGUID;
            var restriction = report.Models.SelectMany(i => i.Restrictions).First(i => i.Prompt != PromptType.None && !i.IsEnum && !i.IsDateTime);
            restriction.PlaceHolder = "a\" data-test=\"b";
            report.InitForExecution();
            var execution = new ReportExecution() { Report = report };
            execution.RenderHTMLDisplayForViewer();
            var html = File.ReadAllText(report.HTMLDisplayFilePath);
            StringAssert.Contains(html, "placeholder=\"a&quot;");
            Assert.IsFalse(html.Contains("a\" data-test=\"b"));
        }
    }
}
