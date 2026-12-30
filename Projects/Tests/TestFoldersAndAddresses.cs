//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Seal.Helpers;
using Seal.Model;
using Seal.Renderer;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Test
{
    /// <summary>
    /// Personal folders, folder names, operators of the restrictions and addresses requested by the HTML result
    /// </summary>
    [TestClass]
    public class TestFoldersAndAddresses
    {
        static Repository _repository;

        [ClassInitialize]
        public static void Init(TestContext context)
        {
            _repository = Repository.Create();
        }

        [TestMethod]
        [DataRow(".")]
        [DataRow("..")]
        [DataRow(". .")]
        [DataRow("...")]
        [DataRow("   ")]
        public void PersonalFolderOfAUserNamedWithDots(string name)
        {
            var folder = _repository.GetPersonalFolder(new SecurityUser(_repository.Security) { WebUserName = name });
            try
            {
                Assert.AreEqual(Path.GetFullPath(_repository.PersonalFolder).TrimEnd(Path.DirectorySeparatorChar), Path.GetDirectoryName(Path.GetFullPath(folder)));
                Assert.AreEqual(new string('_', name.Length + 1), Path.GetFileName(folder));
            }
            finally
            {
                if (Path.GetFileName(folder).Trim('_') == "" && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
        }

        [TestMethod]
        public void PersonalFolderNamesAreKept()
        {
            foreach (var name in new[] { "test.folder.name", ".test_folder_name", "test_folder_name Jr" })
            {
                var folder = _repository.GetPersonalFolder(new SecurityUser(_repository.Security) { WebUserName = name });
                try { Assert.AreEqual(name, Path.GetFileName(folder)); }
                finally { if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); }
            }
        }

        static SecurityUser newUser(string name)
        {
            var group = new SecurityGroup() { Name = "Test", GUID = Guid.NewGuid().ToString(), PersFolderRight = PersonalFolderRight.Files };
            group.Folders.Add(new SecurityFolder() { Path = "\\", FolderRight = FolderRight.Edit, UseSubFolders = true });
            var user = new SecurityUser(_repository.Security) { WebUserName = name, Name = name };
            user.SecurityGroups.Add(group);
            Assert.IsTrue(user.IsAuthenticated);
            return user;
        }

        [TestMethod]
        public void SystemFoldersAreHiddenWhateverTheCase()
        {
            foreach (var name in new[] { "_Schedules", "_schedules", "_SCHEDULES", "_Agents", "_agents" }) Assert.IsTrue(Repository.IsPersonalSystemFolder(name), name);
            foreach (var name in new[] { "Schedules", "_Schedules2", "", null }) Assert.IsFalse(Repository.IsPersonalSystemFolder(name), name);

            var user = newUser("test_system_folders");
            foreach (var name in new[] { "_schedules", "_AGENTS", "_schedules" + Path.DirectorySeparatorChar + "x" })
                Assert.Throws<Exception>(() => user.GetFolder(SWIFolder.GetPersonalRoot() + Path.DirectorySeparatorChar + name), name);
        }

        [TestMethod]
        public void ShortFolderNamesAreRefused()
        {
            if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Windows only");
            var user = newUser("test_short_names");
            var personal = _repository.GetPersonalFolder(user);
            var root = SWIFolder.GetPersonalRoot() + Path.DirectorySeparatorChar;
            try
            {
                Directory.CreateDirectory(Path.Combine(personal, "Confidential", "Long sub folder"));
                Directory.CreateDirectory(Path.Combine(personal, "Year~1"));
                Directory.CreateDirectory(Path.Combine(personal, "_Schedules"));
                if (!Directory.Exists(Path.Combine(personal, "CONFID~1"))) Assert.Inconclusive("No short name on this disk");

                foreach (var name in new[] { "CONFID~1", "confid~1", "CONFID~1\\Long sub folder", "Confidential\\LONGSU~1", "_SCHED~1" })
                {
                    Assert.IsTrue(FileHelper.HasShortFolderName(personal, "\\" + name), name);
                    Assert.Throws<Exception>(() => user.GetFolder(root + name), name);
                }
                //Real names, existing or to create
                foreach (var name in new[] { "Confidential", "confidential\\Long sub folder", "Year~1", "year~1", "New~1", "New~1\\Sub~2" })
                {
                    Assert.IsFalse(FileHelper.HasShortFolderName(personal, "\\" + name), name);
                    Assert.IsNotNull(user.GetFolder(root + name), name);
                }
            }
            finally
            {
                Directory.Delete(personal, true);
            }
        }

        static ReportRestriction postOperator(string posted, Action<ReportRestriction> init = null)
        {
            var report = Report.LoadFromFile(Path.Combine(_repository.ReportsFolder, "Samples", "02-Restrictions (Orders).srex"), Repository.Create());
            report.CurrentViewGUID = report.ViewGUID;
            report.InitForExecution();
            //Free text restriction prompted
            var restriction = report.AllRestrictions.First();
            restriction.Prompt = PromptType.Prompt;
            restriction.TypeEd = ColumnType.Text;
            restriction.EnumGUIDEL = ReportElement.kClearEnumGUID;
            Assert.IsTrue(restriction.IsText && !restriction.IsEnum && report.ExecutionPromptedRestrictions.Contains(restriction));
            restriction.Operator = Operator.Contains;
            restriction.OperatorStyle = RestrictionOperatorStyle.Visible;
            init?.Invoke(restriction);
            report.InputRestrictions.Add(restriction.OperatorHtmlId, posted);
            report.InputRestrictions.Add(restriction.ValueHtmlId + "_1", "a");
            foreach (var item in report.AllRestrictions) item.ValidationErrors = "";
            new ReportExecution() { Report = report }.CheckInputRestrictions();
            return restriction;
        }

        [TestMethod]
        public void OperatorsOfTheListAreAccepted()
        {
            foreach (var op in new[] { Operator.Equal, Operator.NotContains, Operator.Contains, Operator.IsEmpty })
            {
                var restriction = postOperator(op.ToString());
                Assert.AreEqual(op, restriction.Operator);
                Assert.IsTrue(string.IsNullOrEmpty(restriction.ValidationErrors), restriction.ValidationErrors);
                Assert.AreEqual("a", restriction.Value1);
            }
            Assert.AreEqual(Operator.IsNull, postOperator("IsNull", r => r.OperatorStyle = RestrictionOperatorStyle.VisibleWithNulls).Operator);
            //Operator of the report not proposed by the list, unchanged
            var current = postOperator("IsNull", r => r.Operator = Operator.IsNull);
            Assert.AreEqual(Operator.IsNull, current.Operator);
            Assert.IsTrue(string.IsNullOrEmpty(current.ValidationErrors));
        }

        [TestMethod]
        public void OtherOperatorsAreRefused()
        {
            foreach (var posted in new[] { "IsNull", "IsNotNull", "999", "unknown" })
            {
                var restriction = postOperator(posted);
                Assert.AreEqual(Operator.Contains, restriction.Operator, posted);
                Assert.IsFalse(string.IsNullOrEmpty(restriction.ValidationErrors), posted);
            }
            //Value only: the operator is never changed
            foreach (var posted in new[] { "ValueOnly", "Equal", "IsNull" })
            {
                var restriction = postOperator(posted, r => r.Operator = Operator.ValueOnly);
                Assert.AreEqual(Operator.ValueOnly, restriction.Operator, posted);
                Assert.IsTrue(string.IsNullOrEmpty(restriction.ValidationErrors), posted);
            }
            Assert.AreEqual(Operator.Contains, postOperator("Equal", r => r.OperatorStyle = RestrictionOperatorStyle.NotModifiable).Operator);
        }

        [TestMethod]
        public async Task LocalAddresses()
        {
            foreach (var url in new[] { "http://localhost/", "http://LOCALHOST:8080/x", "http://localhost./", "http://a.localhost/", "http://127.0.0.1:5000/", "http://127.9.9.9/", "http://2130706433/", "http://0.0.0.0/", "http://[::1]/", "http://[::]/", "http://[::ffff:127.0.0.1]/", "http://169.254.169.254/latest", "http://[::ffff:169.254.169.254]/", "http://[fe80::1]/", "http://[fd00:ec2::254]/" })
                Assert.IsTrue(await HeadlessBrowser.IsLocalAddress(url), url);
            foreach (var url in new[] { "http://192.168.1.10/logo.png", "http://10.0.0.5/", "https://93.184.216.34/", "http://[2001:db8::1]/", "http://unknown-host.invalid/", "data:image/png;base64,AA", "blob:null/1", "about:blank", "file:///C:/temp/a.png" })
                Assert.IsFalse(await HeadlessBrowser.IsLocalAddress(url), url);
        }

        [TestMethod]
        public async Task ResultPageCannotRequestTheServer()
        {
            var html = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".html");
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            //Requests received: the browser may open a connection in advance without sending anything
            var requests = new ConcurrentQueue<string>();
            var server = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        using var client = await listener.AcceptTcpClientAsync();
                        var stream = client.GetStream();
                        var buffer = new byte[4096];
                        var length = await stream.ReadAsync(buffer);
                        if (length == 0) continue;
                        requests.Enqueue(Encoding.ASCII.GetString(buffer, 0, length).Split('\r')[0]);
                        await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok"u8.ToArray());
                    }
                }
                catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException || ex is OperationCanceledException || ex is IOException) { }
            });
            try
            {
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                File.WriteAllText(html, $"<html><body><img src='http://127.0.0.1:{port}/a.png'><iframe src='http://localhost:{port}/b'></iframe><script>fetch('http://2130706433:{port}/c').catch(function () {{ }});</script></body></html>");
                await using (var browser = await HeadlessBrowser.Open(_repository, html)) await Task.Delay(300);
                Assert.AreEqual("", string.Join(", ", requests));

                HeadlessBrowser.AllowLocalAddresses = true;
                await using (var browser = await HeadlessBrowser.Open(_repository, html)) await Task.Delay(300);
                Assert.IsTrue(requests.Count > 0, "allowed by the option");
            }
            finally
            {
                HeadlessBrowser.AllowLocalAddresses = false;
                listener.Stop();
                await server;
                File.Delete(html);
            }
        }
    }
}
