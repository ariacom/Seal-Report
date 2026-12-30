//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SealWebServer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Test
{
    /// <summary>
    /// Calls of the Web Interface from another web site: origins of the configuration and actions changing data
    /// </summary>
    [TestClass]
    public class TestWebRequestOrigin
    {
        static readonly string[] _allowed = new[] { "https://intranet.test" };

        [TestMethod]
        //Pages of the server
        [DataRow("https://seal.test", "same-origin", null, true)]
        [DataRow("http://seal.test", null, null, true)]
        [DataRow("http://seal.test:8080", null, null, true)]
        //Browser behind a reverse proxy which does not forward the host
        [DataRow("https://public.test", "same-origin", null, true)]
        [DataRow("http://public.test", null, "public.test", true)]
        [DataRow("http://public.test", null, "public.test:8080, proxy", true)]
        [DataRow("http://public.test", null, null, false)]
        //Scripts and applications, address typed by the user
        [DataRow(null, null, null, true)]
        [DataRow(null, "none", null, true)]
        //Declared web site
        [DataRow("https://intranet.test", "cross-site", null, true)]
        [DataRow("https://INTRANET.test", null, null, true)]
        //Other web sites
        [DataRow("https://other.test", "cross-site", null, false)]
        [DataRow("https://other.test", null, null, false)]
        [DataRow("https://portal.seal.test", "same-site", null, false)]
        [DataRow("https://seal.test:8443", "same-site", null, false)]
        [DataRow("http://intranet.test", "cross-site", null, false)]
        [DataRow("https://intranet.test.other.test", null, null, false)]
        [DataRow(null, "cross-site", null, false)]
        [DataRow("null", null, null, false)]
        [DataRow("null", "cross-site", null, false)]
        public void OriginOfTheRequest(string origin, string fetchSite, string forwardedHost, bool expected)
        {
            var request = new DefaultHttpContext().Request;
            request.Host = new HostString("seal.test");
            if (origin != null) request.Headers["Origin"] = origin;
            if (fetchSite != null) request.Headers["Sec-Fetch-Site"] = fetchSite;
            if (forwardedHost != null) request.Headers["X-Forwarded-Host"] = forwardedHost;
            Assert.AreEqual(expected, RequestOrigin.IsAllowed(request, _allowed));
        }

        [TestMethod]
        //Same rule as the other calls
        [DataRow("https://seal.test", "same-origin", null, true)]
        [DataRow(null, null, null, true)]
        [DataRow("https://intranet.test", "cross-site", null, true)]
        [DataRow("https://other.test", "cross-site", "https://intranet.test/", false)]
        //Link followed by the user: no origin
        [DataRow(null, "none", null, true)]
        [DataRow(null, "cross-site", "https://other.test/page", false)]
        [DataRow(null, "cross-site", "https://intranet.test.other.test/", false)]
        [DataRow(null, "cross-site", null, false)]
        [DataRow(null, "cross-site", "https://intranet.test/page?a=1", true)]
        public void SessionChosenByTheRequest(string origin, string fetchSite, string referer, bool expected)
        {
            var request = new DefaultHttpContext().Request;
            request.Host = new HostString("seal.test");
            if (origin != null) request.Headers["Origin"] = origin;
            if (fetchSite != null) request.Headers["Sec-Fetch-Site"] = fetchSite;
            if (referer != null) request.Headers["Referer"] = referer;
            Assert.AreEqual(expected, RequestOrigin.IsSessionAllowed(request, _allowed));
        }

        [TestMethod]
        public void OriginsOfTheConfiguration()
        {
            var result = RequestOrigin.Parse(new[] { " https://Intranet.test/ ", "https://intranet.test:443", "http://localhost:5169", "", "*", "https://*.test", "https://intranet.test/app", "intranet.test", "ftp://intranet.test", "null" }, out var invalid);
            CollectionAssert.AreEqual(new[] { "https://intranet.test", "http://localhost:5169" }, result);
            CollectionAssert.AreEqual(new[] { "*", "https://*.test", "https://intranet.test/app", "intranet.test", "ftp://intranet.test", "null" }, invalid);
            Assert.IsEmpty(RequestOrigin.Parse(null, out invalid));
            Assert.IsEmpty(invalid);
        }

        //Actions which can be called without [ChangesData]: they only read data, or they are the single sign-on, the links to a report or a page, or the actions of a report execution (protected by the random execution GUID)
        static readonly HashSet<string> _otherActions = new HashSet<string>()
        {
            "Main", "Login", "AccountLink", "AccountLogout", "McpAuthorize",
            "SWExecuteReport", "SWExecuteReportToResult", "SWExecuteReportExecutions", "SWViewFile", "SWIViewHelpFile",
            "ActionExecuteReport", "ActionResetRestrictions", "ActionNavigate", "ActionGetNavigationLinks", "ActionRefreshReport", "Result", "OutputResult", "ActionCancelReport", "ActionUpdateViewParameter",
            "ViewResult", "ActionSendFeedback", "HtmlResultFile", "ActionGetTableData", "ActionUpdateEnumValues", "ActionGetEnumValues", "ActionExecuteFromTrigger", "ActionExecuteFromTriggerNewWindow", "ActionSaveWebScheduleRestrictions",
            "SWIGetMcpTokens", "SWIGetRootMenu", "SWIGetRootFolders", "SWIGetFolderDetail", "SWISearch", "SWIGetReportDetail", "SWIGetUserProfile", "SWIGetCultures", "SWITranslate", "SWIGetVersions",
            "SWIGetAIAgentSamplePrompts", "SAIGetAgentChats", "SWIGetUserAgents", "SWIGetAIAgentProgress", "SWIGetWebSchedules", "SWIGetWebSchedule", "SWIGetReportSchedule"
        };

        [TestMethod]
        public void ActionsChangingDataAreProtected()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "SealWebServer", "Controllers"))) dir = dir.Parent;
            Assert.IsNotNull(dir, "SealWebServer source folder not found");

            var missing = new List<string>();
            var count = 0;
            foreach (var file in Directory.GetFiles(Path.Combine(dir.FullName, "SealWebServer", "Controllers"), "HomeController*.cs").Where(i => !i.EndsWith("Editor.cs")))
            {
                var lines = File.ReadAllLines(file);
                for (int i = 1; i < lines.Length; i++)
                {
                    //Public method of the controller (not of a nested class) = action
                    var match = Regex.Match(lines[i], @"^ {8}public (?:async )?(?!class|static|override)[\w<>]+ (\w+)\(");
                    if (!match.Success || lines[i - 1].Contains("[NonAction]")) continue;
                    count++;
                    var isProtected = lines[i - 1].Trim() == "[ChangesData]";
                    if (isProtected == _otherActions.Contains(match.Groups[1].Value)) missing.Add(match.Groups[1].Value);
                }
            }
            Assert.IsGreaterThan(70, count, "Too few actions found: the source scan is broken");
            Assert.IsEmpty(missing, "Actions to protect with [ChangesData] if they change data, or to add to the list of the test: " + string.Join(", ", missing));
        }
    }
}
