//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PuppeteerSharp;
using Seal.Helpers;
using Seal.Model;
using Seal.Renderer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Test
{
    /// <summary>
    /// Values given by a user who only views a report (view parameters, filter of a list, name of a file): they are never executed, and the result page cannot show the files of the server
    /// </summary>
    [TestClass]
    public class TestUserInputSecurity
    {
        static Report loadReport(string name = "01-Simple list (Products).srex")
        {
            var repository = Repository.Create();
            var report = Report.LoadFromFile(Path.Combine(repository.ReportsFolder, "Samples", name), repository);
            report.CurrentViewGUID = report.ViewGUID;
            report.InitForExecution();
            return report;
        }

        [TestMethod]
        public void ViewerSetsOnlyTheParametersOfTheResultPage()
        {
            var report = loadReport();
            var view = report.ExecutionView;
            foreach (var name in new[] { "additional_js", "additional_css", "restrictions_header", "report_summary", "refresh_rate", Parameter.EnableResultsMenuParameter, Parameter.ServerPaginationParameter, "unknown" })
            {
                var before = view.GetValue(name);
                Assert.ThrowsExactly<Exception>(() => report.UpdateViewParameter(view.ViewId, name, "1", false), name);
                Assert.AreEqual(before, view.GetValue(name), name);
            }

            //Parameters set by the buttons of the page
            report.UpdateViewParameter(view.ViewId, "information_mode", "enabledshown", false);
            Assert.AreEqual("enabledshown", view.GetValue("information_mode"));
            report.UpdateViewParameter(view.ViewId, "messages_mode", "enabledshownexec", false);
            Assert.AreEqual("enabledshownexec", view.GetValue("messages_mode"));
            foreach (var name in new[] { "show_guide", "restriction_button", Parameter.AutoScrollParameter })
            {
                report.UpdateViewParameter(view.ViewId, name, "false", false);
                Assert.IsFalse(view.GetBoolValue(name), name);
                report.UpdateViewParameter(view.ViewId, name, "true", false);
                Assert.IsTrue(view.GetBoolValue(name), name);
            }
            foreach (var value in new[] { "</script><script>alert(1)</script>", "other" })
            {
                Assert.ThrowsExactly<Exception>(() => report.UpdateViewParameter(view.ViewId, "information_mode", value, false));
                Assert.ThrowsExactly<Exception>(() => report.UpdateViewParameter(view.ViewId, "show_guide", value, false));
            }
        }

        [TestMethod]
        public void ViewerSetsTheResultOptions()
        {
            var report = loadReport();
            var view = report.ExecutionView;
            //Every option accepts the values proposed by the panel
            foreach (var option in report.ResultOptionParameters)
            {
                var values = option.Type == ViewParameterType.Boolean ? new[] { "True", "False" } :
                    option.Type == ViewParameterType.Enum ? option.EnumValues :
                    option.Type == ViewParameterType.Numeric ? new[] { "2" } :
                    option.Type == ViewParameterType.Double ? new[] { "0.8", "1" } : new[] { "My text: l'été 2026, 100% <b>bold</b>" };
                foreach (var value in values.Append(option.Value).ToList())
                {
                    report.UpdateViewParameter(view.ViewId, option.ResultOptionName, value, true);
                    Assert.AreEqual(value, option.Value, option.ResultOptionName);
                }
            }
            Assert.IsTrue(report.ResultOptionParameters.Any(i => i.Type == ViewParameterType.Double) && report.ResultOptionParameters.Any(i => i.Type == ViewParameterType.Enum));

            //The summary is rendered as HTML
            var summary = report.ResultOptionParameters.First(i => i.Name == "report_summary");
            report.UpdateViewParameter(view.ViewId, summary.ResultOptionName, "<b>ok</b>", true);
            foreach (var value in new[] { "<script>alert(1)</script>", "<iframe src='file:///c:/x.txt'></iframe>", "<img src=x onerror=alert(1)>" })
            {
                Assert.ThrowsExactly<Exception>(() => report.UpdateViewParameter(view.ViewId, summary.ResultOptionName, value, true), value);
            }
            Assert.AreEqual("<b>ok</b>", summary.Value);
        }

        [TestMethod]
        public void TabsToShowAcceptsSeveralTabs()
        {
            var report = loadReport();
            var tabs = new Parameter() { ResultOptionName = Parameter.ResultOptionNameTabs, Enums = new[] { "Tab 1", "Tab 2", "Tab 3" } };
            report.ResultOptionParameters.Add(tabs);
            var viewId = report.ExecutionView.ViewId;
            foreach (var value in new[] { "Tab 1|Tab 3", "Tab 2", "" })
            {
                report.UpdateViewParameter(viewId, tabs.ResultOptionName, value, true);
                Assert.AreEqual(value, tabs.Value);
            }
            Assert.ThrowsExactly<Exception>(() => report.UpdateViewParameter(viewId, tabs.ResultOptionName, "Tab 1|<script>", true));
        }

        //Filter typed in a list built by a script: returned as is by the script, whatever its text
        [TestMethod]
        public void FilterOfAListStaysAText()
        {
            var repository = Repository.Create();
            var enumList = new MetaEnum()
            {
                Name = "Test",
                IsDynamic = true,
                IsDbRefresh = true,
                FilterChars = 1,
                ScriptDisplay = @"@{
    MetaEnum enumList = Model;
    enumList.NewValues.Clear();
    //Comment with the keyword '{EnumFilter}' of the default script
    /* Other comment {EnumFilter} */
    @* Razor comment {EnumFilter} *@
    string filter = {EnumFilter};
    enumList.NewValues.Add(new MetaEV() { Id = filter });
}"
            };
            Assert.IsTrue(enumList.HasDynamicDisplay);
            const string code = "enumList.NewValues.Add(new MetaEV() { Id = \"INJECTED\" });";
            foreach (var filter in new[] { "abc", "l'été \"x\" \\ 100%", "x\n" + code + " //", "x\r\n" + code + " //", "x\u2028" + code + " //", "x\u0085" + code + " //", "x */ " + code + " /*", "x *@ " + code + " @*", "\"; " + code + " //", "\\\"; " + code + " //", "@(1+1)" })
            {
                var values = enumList.GetSubSetValues(filter, null);
                Assert.AreEqual(1, values.Count, filter);
                Assert.AreEqual(filter, values[0].Id);
            }
        }

        [TestMethod]
        public void NameOfAFileIsNotExecuted()
        {
            foreach (var name in new[] { "@(1337+8022)", "@{throw new System.Exception();}", "kit list" })
            {
                var report = loadReport();
                //Report renamed: name of the file without display name
                report.DisplayName = "";
                report.FilePath = Path.Combine(Path.GetTempPath(), name + ".srex");
                Assert.AreEqual(name, report.ExecutionName);

                //Drill navigation from this report
                report.ExecutionGUID = Guid.NewGuid().ToString();
                var execution = new ReportExecution() { Report = report };
                execution.RootReport = report;
                var context = new NavigationContext();
                context.SetNavigation(execution);
                var navigation = "exe=" + report.ExecutionGUID + "&src=a&dst=b&val=c";
                report.AllowedNavigations.Add(navigation);
                var target = context.Navigate(navigation, execution, true).Report;
                Assert.IsTrue(string.IsNullOrEmpty(target.DisplayName));
                Assert.AreEqual(name, target.ExecutionName);
                //Name with the value of the navigation, kept by the next navigations
                target.NavigationName = name + " > @(1+1)";
                Assert.AreEqual(name + " > @(1+1)", target.Clone().ExecutionName);
            }

            //A script written in the display name is still executed
            var scripted = loadReport();
            scripted.DisplayName = "@(1337+8022)";
            Assert.AreEqual("9359", scripted.ExecutionName);
        }

        [TestMethod]
        [DataRow("@(1+1).srex", true)]
        [DataRow(" @x.srex", true)]
        [DataRow("@x.srln", true)]
        [DataRow("@x.txt", false)]
        [DataRow("a@b.srex", false)]
        [DataRow("List.srex", false)]
        public void ScriptReportNames(string name, bool expected)
        {
            Assert.AreEqual(expected, FileHelper.HasScriptReportName(Path.Combine(Path.GetTempPath(), name)));
        }

        [TestMethod]
        public void LocalFilesOfTheResultPage()
        {
            var html = Path.Combine(Path.GetTempPath(), "My result.html");
            string url(string path) => new Uri(path).AbsoluteUri;
            foreach (var allowed in new[] { url(html), url(Path.Combine(Path.GetTempPath(), "logo.png")), "https://sealreport.org/x", "data:image/png;base64,AA", "blob:null/1" }) Assert.IsTrue(HeadlessBrowser.IsAllowedRequest(allowed, html), allowed);
            foreach (var refused in new[] { url(Path.Combine(Path.GetTempPath(), "other.html")), url(Path.Combine(Path.GetTempPath(), "Security.xml")), "FILE:///etc/passwd", "file:///etc/passwd?x=.png", "file:///etc/passwd#.png", "file:///etc/", "file://server/share/logo.png" }) Assert.IsFalse(HeadlessBrowser.IsAllowedRequest(refused, html), refused);
        }

        //Path of the result on Linux and on a network share
        [TestMethod]
        [DataRow("/tmp/_Seal_Report.Temp/My result.html", "file:///tmp/_Seal_Report.Temp/My%20result.html", true)]
        [DataRow("/tmp/_Seal_Report.Temp/My result.html", "file:///tmp/_Seal_Report.Temp/logo.png", true)]
        [DataRow("/tmp/_Seal_Report.Temp/My result.html", "file:///etc/passwd", false)]
        [DataRow("/tmp/_Seal_Report.Temp/My result.html", "file://tmp/logo.png", false)]
        [DataRow("\\\\server\\share\\result.html", "file://server/share/logo.png", true)]
        [DataRow("\\\\server\\share\\result.html", "file://other/share/logo.png", false)]
        public void LocalFilesByPathOfTheResult(string htmlPath, string url, bool expected)
        {
            Assert.AreEqual(expected, HeadlessBrowser.IsAllowedRequest(url, htmlPath));
        }

        [TestMethod]
        public async Task ResultPageCannotShowAFileOfTheServer()
        {
            var repository = Repository.Create();
            var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(folder);
            try
            {
                const string marker = "SECRET_MARKER";
                var secret = Path.Combine(folder, "secret.txt");
                File.WriteAllText(secret, marker);
                File.WriteAllText(Path.Combine(folder, "local.js"), "window.localScript = true;");
                File.WriteAllBytes(Path.Combine(folder, "pixel.png"), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
                var secretUrl = new Uri(secret).AbsoluteUri;
                var bodies = new Dictionary<string, string>()
                {
                    { "iframe", $"<iframe src='{secretUrl}'></iframe>" },
                    { "script", $"<script>var f = document.createElement('iframe'); f.src = '{secretUrl}'; document.body.appendChild(f);</script>" },
                    { "srcdoc", $"<iframe srcdoc=\"<iframe src='{secretUrl}'></iframe>\"></iframe>" },
                    { "object", $"<object data='{secretUrl}'></object><embed src='{secretUrl}'>" },
                    { "location", $"<script>setTimeout(function() {{ location.href = '{secretUrl}'; }}, 50);</script>" },
                    { "folder", $"<iframe src='{new Uri(folder + Path.DirectorySeparatorChar).AbsoluteUri}'></iframe>" },
                };
                foreach (var body in bodies)
                {
                    var html = Path.Combine(folder, "result " + body.Key + ".html");
                    File.WriteAllText(html, $"<html><body><script src='local.js'></script><img id='pixel' src='pixel.png'>{body.Value}</body></html>");
                    await using var browser = await HeadlessBrowser.Open(repository, html);
                    await Task.Delay(300);
                    var texts = "";
                    foreach (var frame in browser.Page.Frames)
                    {
                        try { texts += await frame.GetContentAsync(); } catch (PuppeteerException) { }
                    }
                    Assert.IsFalse(texts.Contains(marker), body.Key);
                    Assert.IsFalse(texts.Contains("secret.txt</a>"), body.Key);
                    if (body.Key != "location")
                    {
                        //The resources of the result are loaded
                        Assert.IsTrue(await browser.Page.EvaluateExpressionAsync<bool>("window.localScript === true && document.getElementById('pixel').naturalWidth === 1"), body.Key);
                    }
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
