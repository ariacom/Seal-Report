//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Seal.Helpers;
using Seal.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Test
{
    /// <summary>
    /// Report code levels: marking of the SQL/script properties with [SealCode] and checks of the ReportCodeGuard.
    /// </summary>
    [TestClass]
    public class TestReportCodeGuard
    {
        static string FindSourceFolder()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "SealLibraryWin");
                if (Directory.Exists(Path.Combine(candidate, "Model"))) return candidate;
                candidate = Path.Combine(dir.FullName, "Projects", "SealLibraryWin");
                if (Directory.Exists(Path.Combine(candidate, "Model"))) return candidate;
                dir = dir.Parent;
            }
            return null;
        }

        /// <summary>
        /// Every property edited with the TemplateTextEditor or the SQLEditor (Razor script or SQL) in Seal.Model and the renderers must have the [SealCode] attribute.
        /// The editors are declared only in the Windows build, so the sources are scanned and the attribute is checked by reflection on the compiled library.
        /// </summary>
        [TestMethod]
        public void CodePropertiesHaveSealCodeAttribute()
        {
            var sourceFolder = FindSourceFolder();
            Assert.IsNotNull(sourceFolder, "SealLibraryWin source folder not found");

            var files = Directory.GetFiles(Path.Combine(sourceFolder, "Model"), "*.cs").ToList();
            files.Add(Path.Combine(sourceFolder, "Renderers", "RootRenderer.cs"));

            var classRegex = new Regex(@"^\s*public\s+(?:abstract\s+|sealed\s+|partial\s+)*class\s+(\w+)");
            var editorRegex = new Regex(@"\[Editor\(typeof\((TemplateTextEditor|SQLEditor)\)");
            var propertyRegex = new Regex(@"^\s*public\s+(?:new\s+|override\s+|virtual\s+)*[\w<>\[\],\s]+?\s(\w+)\s*(\{.*)?$");
            var assembly = typeof(Report).Assembly;
            var missing = new List<string>();
            int count = 0;

            foreach (var file in files)
            {
                string editor = null;
                bool sealCodeInSource = false;
                //Classes declared in the file (nested classes included), as compiled in SealLibrary (a Windows only class is not)
                var classNames = new List<string>();
                foreach (var line in File.ReadAllLines(file))
                {
                    var classMatch = classRegex.Match(line);
                    if (classMatch.Success) { classNames.Add(classMatch.Groups[1].Value); editor = null; continue; }
                    var editorMatch = editorRegex.Match(line);
                    if (editorMatch.Success) { editor = editorMatch.Groups[1].Value; sealCodeInSource = false; continue; }
                    if (editor == null) continue;
                    if (line.Contains("[SealCode(")) sealCodeInSource = true;
                    if (line.TrimStart().StartsWith("[") || line.TrimStart().StartsWith("#")) continue;

                    var propertyMatch = propertyRegex.Match(line);
                    if (!propertyMatch.Success) continue;
                    var propertyName = propertyMatch.Groups[1].Value;
                    count++;
                    var types = assembly.GetTypes().Where(i => classNames.Contains(i.Name)).ToList();
                    var property = types.Select(i => i.GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)).LastOrDefault(i => i != null);
                    var ok = property != null ? property.GetCustomAttribute<SealCodeAttribute>(false) != null : sealCodeInSource && types.Count == 0;
                    if (!ok) missing.Add($"{classNames.LastOrDefault()}.{propertyName} ({editor}, {Path.GetFileName(file)})");
                    editor = null;
                }
            }

            Assert.IsGreaterThan(50, count, "Too few code properties found: the source scan is broken");
            Assert.IsEmpty(missing, "Properties edited as SQL or script without [SealCode]: " + string.Join(", ", missing));
        }

        const string ReportStart = @"<?xml version=""1.0""?>
<Report xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"" xmlns:xsd=""http://www.w3.org/2001/XMLSchema"">
  <GUID>r1</GUID>
  <Models>
    <ReportModel>
      <GUID>m1</GUID>
      <Name>model</Name>
      <Elements>
        <ReportElement>
          <GUID>e1</GUID>
          <Name>Orders.OrderID</Name>
          <DisplayName>Order</DisplayName>
";
        const string ReportEnd = @"
        </ReportElement>
      </Elements>
      <Restriction>{0}</Restriction>
    </ReportModel>
  </Models>
</Report>";

        static string GetXml(string elementContent, string restriction = "[f1] AND ([f2] OR NOT [f3])")
        {
            return ReportStart + elementContent + string.Format(ReportEnd, restriction);
        }

        [TestMethod]
        public void MetadataReportIsAccepted()
        {
            Assert.IsEmpty(ReportCodeGuard.Check(GetXml("<Format>N0</Format>"), null, ReportCodeLevel.Metadata));
        }

        [TestMethod]
        public void AliasOfASqlModelIsSql()
        {
            string xml(string alias) => GetXml("<Format>N0</Format>").Replace("<Restriction>", "<Table><GUID>t1</GUID></Table><Alias>" + alias + "</Alias><Restriction>");
            Assert.IsEmpty(ReportCodeGuard.Check(xml("Master"), null, ReportCodeLevel.Metadata));
            var messages = ReportCodeGuard.Check(xml("Master, Orders o"), null, ReportCodeLevel.Metadata);
            Assert.HasCount(1, messages);
            StringAssert.Contains(messages[0], "Alias");
            Assert.IsEmpty(ReportCodeGuard.Check(xml("Master, Orders o"), null, ReportCodeLevel.Sql));
            //Already in the report
            Assert.IsEmpty(ReportCodeGuard.Check(xml("Master, Orders o"), xml("Master, Orders o"), ReportCodeLevel.Metadata));
        }

        [TestMethod]
        public void NewScriptIsRefused()
        {
            var xml = GetXml("<CellScript>@{ ResultCell cell = Model; }</CellScript>");
            var messages = ReportCodeGuard.Check(xml, null, ReportCodeLevel.Metadata);
            Assert.HasCount(1, messages);
            StringAssert.Contains(messages[0], "CellScript of element 'Orders.OrderID' requires the Scripts level");
            Assert.IsNotEmpty(ReportCodeGuard.Check(xml, null, ReportCodeLevel.Sql));
            Assert.IsEmpty(ReportCodeGuard.Check(xml, null, ReportCodeLevel.Scripts));
        }

        [TestMethod]
        public void ExistingScriptIsAccepted()
        {
            var existing = GetXml("<CellScript>@{ ResultCell cell = Model; }</CellScript>\r\n<Format>N0</Format>");
            var xml = GetXml("<CellScript>\r\n@{ ResultCell cell = Model; }  </CellScript>\r\n<Format>N2</Format>");
            Assert.IsEmpty(ReportCodeGuard.Check(xml, existing, ReportCodeLevel.Metadata));
            //Modified script
            var modified = GetXml("<CellScript>@{ ResultCell cell = Model; cell.Value = 1; }</CellScript>");
            Assert.IsNotEmpty(ReportCodeGuard.Check(modified, existing, ReportCodeLevel.Metadata));
            //Removed script
            Assert.IsEmpty(ReportCodeGuard.Check(GetXml(""), existing, ReportCodeLevel.Metadata));
        }

        [TestMethod]
        public void CustomSqlRequiresSqlLevel()
        {
            var xml = GetXml("<SQL>Orders.Freight * 2</SQL>");
            Assert.IsNotEmpty(ReportCodeGuard.Check(xml, null, ReportCodeLevel.Metadata));
            Assert.IsEmpty(ReportCodeGuard.Check(xml, null, ReportCodeLevel.Sql));
        }

        [TestMethod]
        public void ElementNameIsNotSql()
        {
            //ReportElement inherits MetaColumn: its Name is not the SQL of the column
            Assert.IsEmpty(ReportCodeGuard.Check(GetXml("<Format>N0</Format>").Replace("Orders.OrderID", "1=1; DROP TABLE x"), null, ReportCodeLevel.Metadata));
        }

        [TestMethod]
        public void RestrictionExpressionLevels()
        {
            Assert.IsEmpty(ReportCodeGuard.Check(GetXml("", "[a-1] AND\r\n([b-2] OR NOT [c3])"), null, ReportCodeLevel.Metadata));
            var xml = GetXml("", "[a-1] AND 1=1");
            Assert.IsNotEmpty(ReportCodeGuard.Check(xml, null, ReportCodeLevel.Metadata));
            Assert.IsEmpty(ReportCodeGuard.Check(xml, null, ReportCodeLevel.Sql));
            //Same expression with other GUIDs in the saved report
            Assert.IsEmpty(ReportCodeGuard.Check(xml, GetXml("", "[x-9] AND 1=1"), ReportCodeLevel.Metadata));
        }

        [TestMethod]
        public void RazorTextRequiresScriptsLevel()
        {
            var xml = GetXml("<Format>N0</Format>").Replace("<DisplayName>Order</DisplayName>", "<DisplayName>@Raw(\"x\")</DisplayName>");
            Assert.IsNotEmpty(ReportCodeGuard.Check(xml, null, ReportCodeLevel.Sql));
            Assert.IsEmpty(ReportCodeGuard.Check(xml, null, ReportCodeLevel.Sql, new[] { "@Raw(\"x\")" }));
        }

        [TestMethod]
        public void TableTemplateRequiresScriptsLevel()
        {
            var xml = @"<Report><Sources><ReportSource><GUID>s1</GUID><Name>src</Name><MetaData><Tables><MetaTable><GUID>t1</GUID><Alias>SealMasterTable</Alias>
<TemplateName>CSV</TemplateName><Parameters><Parameter><Name>file_path</Name><Value>C:\secret.csv</Value></Parameter></Parameters></MetaTable></Tables></MetaData></ReportSource></Sources></Report>";
            var messages = ReportCodeGuard.Check(xml, null, ReportCodeLevel.Sql);
            Assert.HasCount(2, messages);
            StringAssert.Contains(messages[0], "TemplateName of table 'SealMasterTable' requires the Scripts level");
            StringAssert.Contains(messages[1], "Value of parameter 'file_path' requires the Scripts level");
            Assert.IsEmpty(ReportCodeGuard.Check(xml, xml, ReportCodeLevel.Metadata));
        }

        [TestMethod]
        public void ActiveHtmlRequiresScriptsLevel()
        {
            Func<string, string> report = guide => $"<Report><Guide>{System.Security.SecurityElement.Escape(guide)}</Guide></Report>";
            Assert.IsEmpty(ReportCodeGuard.Check(report("<b>Select a country</b> then <a href='https://sealreport.org'>execute</a>"), null, ReportCodeLevel.Metadata));
            foreach (var active in new[] { "<script>alert(1)</script>", "<img src=x onerror=alert(1)>", "<a href='javascript:alert(1)'>x</a>", "<iframe src='x'></iframe>" })
                Assert.IsNotEmpty(ReportCodeGuard.Check(report(active), null, ReportCodeLevel.Sql), active);
        }

        [TestMethod]
        public void RawViewParameterValues()
        {
            //The view templates of the in-repo repository (Debug): ChartJS renders chartjs_point_radius without encoding, chartjs_title is encoded with Helper.ToJS
            Repository.Create();
            var template = RepositoryServer.ViewTemplates.First(i => i.Name == "Chart JS");
            Assert.Contains("chartjs_point_radius", template.RawParameterNames);
            Assert.Contains("chartjs_colors", template.RawParameterNames);
            Assert.DoesNotContain("chartjs_title", template.RawParameterNames);

            Func<string, string, string> view = (name, value) => $"<Report><Views><ReportView><GUID>v1</GUID><Name>chart</Name><TemplateName>Chart JS</TemplateName><Parameters><Parameter><Name>{name}</Name><Value>{System.Security.SecurityElement.Escape(value)}</Value></Parameter></Parameters></ReportView></Views></Report>";
            Assert.IsEmpty(ReportCodeGuard.Check(view("chartjs_point_radius", "3"), null, ReportCodeLevel.Metadata));
            Assert.IsEmpty(ReportCodeGuard.Check(view("chartjs_colors", "d3c"), null, ReportCodeLevel.Metadata));
            Assert.IsEmpty(ReportCodeGuard.Check(view("chartjs_title", "Nombre d'entreprises (\"total\")"), null, ReportCodeLevel.Metadata));
            var xml = view("chartjs_point_radius", "1,onClick:function(){alert(1)}");
            var messages = ReportCodeGuard.Check(xml, null, ReportCodeLevel.Sql);
            Assert.HasCount(1, messages);
            StringAssert.Contains(messages[0], "parameter 'chartjs_point_radius' of view 'chart' is rendered as code");
            Assert.IsEmpty(ReportCodeGuard.Check(xml, xml, ReportCodeLevel.Metadata));
            Assert.IsEmpty(ReportCodeGuard.Check(xml, null, ReportCodeLevel.Scripts));
        }

        [TestMethod]
        public void ConnectionAndJoinInReport()
        {
            var xml = @"<Report><Sources><ReportSource><GUID>s1</GUID><Name>src</Name>
<Connections><MetaConnection><GUID>c1</GUID><Name>cnx</Name><DatabaseType>MSSQLServer</DatabaseType></MetaConnection></Connections>
<MetaData><Tables><MetaTable><GUID>t1</GUID><Alias>SealMasterTable</Alias><DynamicColumns>true</DynamicColumns></MetaTable></Tables>
<Joins><MetaJoin><GUID>j1</GUID><Name>join</Name></MetaJoin></Joins></MetaData></ReportSource></Sources></Report>";
            var messages = ReportCodeGuard.Check(xml, null, ReportCodeLevel.Sql);
            Assert.HasCount(1, messages);
            StringAssert.Contains(messages[0], "connection 'cnx' requires the Scripts level");
            messages = ReportCodeGuard.Check(xml, null, ReportCodeLevel.Metadata);
            Assert.HasCount(2, messages);
            //Same connection and join in the saved report
            Assert.IsEmpty(ReportCodeGuard.Check(xml, xml.Replace("\r\n", "\n  "), ReportCodeLevel.Metadata));
            //An empty master table is allowed, a table with columns requires Sql
            var table = Regex.Replace(Regex.Replace(xml, "<Connections>.*</Connections>", ""), "<Joins>.*</Joins>", "");
            Assert.IsEmpty(ReportCodeGuard.Check(table, null, ReportCodeLevel.Metadata));
            table = table.Replace("<DynamicColumns>true</DynamicColumns>", "<Columns><MetaColumn><GUID>k1</GUID><Name>secret.password</Name></MetaColumn></Columns>");
            Assert.IsNotEmpty(ReportCodeGuard.Check(table, null, ReportCodeLevel.Metadata));
            Assert.IsEmpty(ReportCodeGuard.Check(table, null, ReportCodeLevel.Sql));
        }

        const string XsiNamespace = "http://www.w3.org/2001/XMLSchema-instance";

        static Report Deserialize(byte[] content)
        {
            using var reader = System.Xml.XmlReader.Create(new MemoryStream(content));
            return (Report)new System.Xml.Serialization.XmlSerializer(typeof(Report)).Deserialize(reader);
        }

        /// <summary>
        /// A type attribute is used only if XmlSerializer reads it, and the root is always checked as a Report.
        /// </summary>
        [TestMethod]
        public void TypeAttributeIsReadAsTheLoader()
        {
            string task(string ns, string root, string item) => $"<Report xmlns:f='{ns}' {root}><GUID>r</GUID><Tasks><ReportTask {item}><GUID>t</GUID><Name>a</Name><TemplateName>Execute Report</TemplateName></ReportTask></Tasks></Report>";
            foreach (var ns in new[] { "XMLSchema-instance", XsiNamespace + "/", "http://www.w3.org/2001/xmlschema-instance", XsiNamespace })
            {
                foreach (var xml in new[] { task(ns, "", ""), task(ns, "f:type='Parameter'", ""), task(ns, "", "f:type='Parameter'"), task(ns, "f:type='Parameter'", "f:type='Parameter'") })
                {
                    var messages = ReportCodeGuard.Check(xml, null, ReportCodeLevel.Sql);
                    //A type attribute read by the loader is also refused by itself
                    Assert.HasCount(ns == XsiNamespace && xml.Contains("<ReportTask f:type") ? 2 : 1, messages, xml);
                    Assert.IsTrue(messages.Any(i => i.Contains("task 'a' requires the Scripts level")), xml);
                }
            }
            //The loader reads the task: the attribute of another namespace is ignored
            Assert.HasCount(1, Deserialize(System.Text.Encoding.UTF8.GetBytes(task("XMLSchema-instance", "f:type='Parameter'", "f:type='Parameter'"))).Tasks);
        }

        /// <summary>
        /// The loader adds the parameters of every list of a view or an output: all the lists are checked.
        /// </summary>
        [TestMethod]
        public void AllParameterListsAreChecked()
        {
            var resolver = ReportCodeGuard.ViewTemplateResolver;
            try
            {
                Repository.Create();
                ReportCodeGuard.ViewTemplateResolver = name => RepositoryServer.ViewTemplates.FirstOrDefault(i => i.Name == name);
                string list(string name, string value) => $"<{name}><Parameter><Name>additional_js</Name><Value>{value}</Value></Parameter></{name}>";
                string view(string lists) => $"<Report><Views><ReportView><GUID>v</GUID><Name>v</Name><TemplateName>Report</TemplateName>{lists}</ReportView></Views></Report>";
                string output(string lists) => $"<Report><Outputs><ReportOutput><GUID>o</GUID><Name>o</Name>{lists}</ReportOutput></Outputs></Report>";

                var xml = view("<Parameters></Parameters>" + list("Parameters", "alert(1)"));
                Assert.AreEqual("alert(1)", Deserialize(System.Text.Encoding.UTF8.GetBytes(xml)).Views[0].Parameters.Single().Value);
                foreach (var refused in new[] { view(list("Parameters", "alert(1)")), xml, view(list("Parameters", "1") + list("Parameters", "alert(1)")), output("<ViewParameters></ViewParameters>" + list("ViewParameters", "alert(1)")) })
                {
                    var messages = ReportCodeGuard.Check(refused, null, ReportCodeLevel.Sql);
                    Assert.HasCount(1, messages, refused);
                    StringAssert.Contains(messages[0], "additional_js");
                }
                Assert.IsEmpty(ReportCodeGuard.Check(view(list("Parameters", "1") + list("Parameters", "2")), null, ReportCodeLevel.Metadata));
            }
            finally { ReportCodeGuard.ViewTemplateResolver = resolver; }
        }

        /// <summary>
        /// A report file is checked with the encoding used to load it, only UTF-8 and UTF-16 are accepted.
        /// </summary>
        [TestMethod]
        public void FileIsCheckedWithItsEncoding()
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            var ascii = System.Text.Encoding.ASCII;
            string hidden(string encoding) => $"<?xml version=\"1.0\" encoding=\"{encoding}\"?>\n<Report><GUID>r</GUID><Note><![CDATA[a]]~\n></Note><InitScript>@{{ }}</InitScript><Note><![CDATA[b]]></Note></Report>";

            var content = ascii.GetBytes(hidden("hz-gb-2312"));
            Assert.AreEqual("@{ }", Deserialize(content).InitScript);
            Assert.IsNotEmpty(ReportCodeGuard.Check(content, ReportCodeLevel.Metadata, null));
            Assert.IsNotEmpty(ReportCodeGuard.Check(content, ReportCodeLevel.Sql, null));
            Assert.IsEmpty(ReportCodeGuard.Check(content, ReportCodeLevel.Scripts, null));
            //Same bytes in UTF-8: a text, not a script
            content = ascii.GetBytes(hidden("utf-8"));
            Assert.IsTrue(string.IsNullOrEmpty(Deserialize(content).InitScript));
            Assert.IsEmpty(ReportCodeGuard.Check(content, ReportCodeLevel.Metadata, null));

            //Files in UTF-8 and UTF-16, with or without script
            foreach (var encoding in new System.Text.Encoding[] { new System.Text.UTF8Encoding(false), new System.Text.UTF8Encoding(true), System.Text.Encoding.Unicode, System.Text.Encoding.BigEndianUnicode })
            {
                byte[] file(string body) => encoding.GetPreamble().Concat(encoding.GetBytes($"<?xml version=\"1.0\" encoding=\"{(encoding is System.Text.UTF8Encoding ? "utf-8" : "utf-16")}\"?><Report><GUID>r</GUID>{body}</Report>")).ToArray();
                Assert.IsEmpty(ReportCodeGuard.Check(file("<DisplayName>\u00e9t\u00e9</DisplayName>"), ReportCodeLevel.Metadata, null), encoding.WebName);
                var messages = ReportCodeGuard.Check(file("<InitScript>@{ }</InitScript>"), ReportCodeLevel.Metadata, null);
                Assert.HasCount(1, messages);
                StringAssert.Contains(messages[0], "InitScript of the report requires the Scripts level");
            }
            //Without declaration
            Assert.IsEmpty(ReportCodeGuard.Check(ascii.GetBytes("<Report><GUID>r</GUID></Report>"), ReportCodeLevel.Metadata, null));
            Assert.IsNotEmpty(ReportCodeGuard.Check(ascii.GetBytes("not a report"), ReportCodeLevel.Metadata, null));
        }

        /// <summary>
        /// The reports written by the AI tools are saved in UTF-8 and declared in UTF-8.
        /// </summary>
        [TestMethod]
        public void XmlTextIsDeclaredInUtf8()
        {
            var doc = System.Xml.Linq.XDocument.Parse("<?xml version=\"1.0\" encoding=\"hz-gb-2312\"?><Report><GUID>r</GUID></Report>");
            var text = Seal.AI.AIReportWriter.ToXmlText(doc);
            StringAssert.StartsWith(text, "<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            Assert.DoesNotContain("hz-gb-2312", text);
        }

        /// <summary>
        /// A type attribute replacing the class of an element is refused: the name of a table column is SQL, not the name of a ReportElement.
        /// </summary>
        [TestMethod]
        public void OtherTypeIsRefused()
        {
            string xml(string type) => $"<Report xmlns:xsi='{XsiNamespace}'><GUID>r</GUID><Sources><ReportSource><GUID>s</GUID><MetaData><Tables><MetaTable><GUID>t</GUID><Name>T</Name><Columns><MetaColumn {type}><GUID>c</GUID><Name>(select 1)</Name></MetaColumn></Columns></MetaTable></Tables></MetaData></ReportSource></Sources></Report>";
            foreach (var type in new[] { "", "xsi:type='MetaColumn'", "xsi:type='ReportElement'", "xsi:type='ReportRestriction'" }) Assert.IsNotEmpty(ReportCodeGuard.Check(xml(type), null, ReportCodeLevel.Metadata), type);
            Assert.IsEmpty(ReportCodeGuard.Check(xml(""), null, ReportCodeLevel.Sql));
            Assert.IsEmpty(ReportCodeGuard.Check(xml("xsi:type='MetaColumn'"), null, ReportCodeLevel.Sql));
            Assert.IsNotEmpty(ReportCodeGuard.Check(xml("xsi:type='ReportElement'"), null, ReportCodeLevel.Sql));
        }

        /// <summary>
        /// The result of an output is generated in a folder the writer can edit and with his own identity.
        /// </summary>
        [TestMethod]
        public void OutputFolderAndIdentity()
        {
            var repository = Repository.Create();
            var security = new SealSecurity() { Repository = repository };
            var group = new SecurityGroup() { Name = "Mine" };
            group.Folders.Add(new SecurityFolder() { Path = "\\", FolderRight = FolderRight.Execute });
            group.Folders.Add(new SecurityFolder() { Path = "\\Samples", FolderRight = FolderRight.Edit });
            security.Groups.Add(group);
            security.Groups.Add(new SecurityGroup() { Name = "Other" });
            var user = new SecurityUser(security) { Name = "me", WebUserName = "me@test" };
            user.AddSecurityGroup("Mine");
            user.SetFolders();

            string output(string content) => $"<Report><Outputs><ReportOutput><GUID>o</GUID><Name>o</Name>{content}</ReportOutput></Outputs></Report>";
            List<string> check(string content, string existing = null) => ReportCodeGuard.Check(output(content), existing, ReportCodeLevel.Sql, null, user);

            foreach (var accepted in new[] { "", "<FolderPath></FolderPath>", "<FolderPath>%SEALREPORTSREPOSITORY%\\Samples</FolderPath>", "<FolderPath>%SEALREPOSITORY%\\Reports\\Samples</FolderPath>",
                "<UserName>me</UserName>", "<UserName>me@test</UserName>", "<UserGroups>Mine</UserGroups>", "<UserGroups>Mine;\nMine</UserGroups>" })
                Assert.IsEmpty(check(accepted), accepted);
            foreach (var refused in new[] { "<FolderPath>C:\\anywhere</FolderPath>", "<FolderPath>/etc</FolderPath>", "<FolderPath>relative</FolderPath>", "<FolderPath>%SEALREPORTSREPOSITORY%</FolderPath>",
                "<FolderPath>%SEALREPORTSREPOSITORY%\\Samples\\..\\..\\Settings</FolderPath>", "<FolderPath>%SEALREPOSITORY%\\Settings</FolderPath>",
                "<UserName>admin</UserName>", "<UserGroups>Other</UserGroups>", "<UserGroups>Mine;Other</UserGroups>" })
            {
                Assert.HasCount(1, check(refused), refused);
                //Content already saved
                Assert.IsEmpty(check(refused, output(refused)), refused);
                Assert.IsEmpty(ReportCodeGuard.Check(output(refused), null, ReportCodeLevel.Scripts, null, user));
            }
            //The folder of a file server is not a local folder
            var device = new OutputFileServerDevice() { GUID = "ftp" };
            repository.Devices.Add(device);
            Assert.IsEmpty(check("<OutputDeviceGUID>ftp</OutputDeviceGUID><FolderPath>/exports</FolderPath>"));
        }

        [TestMethod]
        public void GuidIsAReference()
        {
            string xml(string guid) => $"<Report><Models><ReportModel><GUID>m</GUID><Restrictions><ReportRestriction><GUID>{guid}</GUID><Name>a</Name></ReportRestriction></Restrictions></ReportModel></Models></Report>";
            foreach (var guid in new[] { "r1", "restr_1-a", Guid.NewGuid().ToString() }) Assert.IsEmpty(ReportCodeGuard.Check(xml(guid), null, ReportCodeLevel.Metadata), guid);
            foreach (var guid in new[] { "(Warning) Restriction lost: x", "a b", "1=1", "x]" })
            {
                Assert.HasCount(1, ReportCodeGuard.Check(xml(guid), null, ReportCodeLevel.Sql), guid);
                Assert.IsEmpty(ReportCodeGuard.Check(xml(guid), xml(guid), ReportCodeLevel.Metadata), guid);
            }
        }

        [TestMethod]
        public void NameAndAliasOfATableAreSql()
        {
            string xml(string content) => $"<Report><Sources><ReportSource><GUID>s</GUID><MetaData><Tables><MetaTable><GUID>t</GUID>{content}</MetaTable></Tables></MetaData></ReportSource></Sources></Report>";
            Assert.IsEmpty(ReportCodeGuard.Check(xml("<Alias>SealMasterTable</Alias>"), null, ReportCodeLevel.Metadata));
            var user = new SecurityUser(new SealSecurity());
            user.CheckSql = (sql, isStatement) => sql.Contains("secret") ? "not allowed" : null;
            foreach (var content in new[] { "<Name>(SELECT a FROM secret) t</Name>", "<Alias>t, secret</Alias>" })
            {
                Assert.IsNotEmpty(ReportCodeGuard.Check(xml(content), null, ReportCodeLevel.Metadata), content);
                Assert.IsEmpty(ReportCodeGuard.Check(xml(content), null, ReportCodeLevel.Sql), content);
                var messages = ReportCodeGuard.Check(xml(content), null, ReportCodeLevel.Sql, null, user);
                Assert.HasCount(1, messages, content);
                StringAssert.Contains(messages[0], "not allowed");
            }
            Assert.IsEmpty(ReportCodeGuard.Check(xml("<Name>dbo.products</Name>"), null, ReportCodeLevel.Sql, null, user));
        }

        [TestMethod]
        public void ContainsHtmlRequiresScripts()
        {
            string xml(string value) => $"<Report><Models><ReportModel><GUID>m</GUID><Elements><ReportElement><GUID>e</GUID><Name>a</Name><ContainsHtml>{value}</ContainsHtml></ReportElement></Elements></ReportModel></Models></Report>";
            Assert.IsEmpty(ReportCodeGuard.Check(xml("false"), null, ReportCodeLevel.Metadata));
            foreach (var value in new[] { "true", "1" })
            {
                Assert.HasCount(1, ReportCodeGuard.Check(xml(value), null, ReportCodeLevel.Sql));
                Assert.IsEmpty(ReportCodeGuard.Check(xml(value), xml(value), ReportCodeLevel.Metadata));
            }
        }

        [TestMethod]
        public void ActiveHtmlIsDecoded()
        {
            foreach (var active in new[] { "java&#115;cript:alert(1)", "java&#x73;cript:alert(1)", "java&#x0000073;cript:alert(1)", "java&#115cript:alert(1)", "java\tscript:alert(1)", "java&#9;script:alert(1)", "java&Tab;script:alert(1)", "javascript&colon;alert(1)", "&#1;javascript:alert(1)" })
                Assert.IsTrue(ReportCodeGuard.HasActiveHtml($"<a href=\"{active}\">x</a>"), active);
            //Controls attached to a form of the page
            foreach (var active in new[] { "<button form=\"f\" formaction=\"https://other.test\">x</button>", "<input type='submit'FORMACTION = //other.test>", "<input/form=f name=a>" })
                Assert.IsTrue(ReportCodeGuard.HasActiveHtml(active), active);
            foreach (var text in new[] { "<a href=\"https://sealreport.org?a=1&amp;b=2\">x</a>", "Prix &#8364; : <b>10&nbsp;%</b>", "Script: a &colon; b", "<a href=\"https://sealreport.org?form=1\">form</a>", null, "" })
                Assert.IsFalse(ReportCodeGuard.HasActiveHtml(text), text);
        }

        /// <summary>
        /// GetNumericValue returns 0 for a parameter having a list of values: such a parameter cannot be rendered with it.
        /// </summary>
        [TestMethod]
        public void NumericValuesOfTheViewsAreNumericParameters()
        {
            var repository = Repository.Create();
            foreach (var template in RepositoryServer.ViewTemplates.Where(i => i.Name.StartsWith("Data Table") || i.Name == "Chart JS"))
            {
                if (!File.Exists(template.FilePath)) continue;
                foreach (Match match in Regex.Matches(File.ReadAllText(template.FilePath), @": @view\.GetNumericValue\(""(\w+)""\)"))
                {
                    var parameter = template.Parameters.FirstOrDefault(i => i.Name == match.Groups[1].Value);
                    if (parameter != null) Assert.AreEqual(ViewParameterType.Numeric, parameter.Type, parameter.Name);
                }
            }
        }

        [TestMethod]
        public void ViewParametersWrittenInAScript()
        {
            var resolver = ReportCodeGuard.ViewTemplateResolver;
            try
            {
                Repository.Create();
                ReportCodeGuard.ViewTemplateResolver = name => RepositoryServer.ViewTemplates.FirstOrDefault(i => i.Name == name && i.Parameters.Count > 0);
                string view(string template, string name, string value) => $"<Report><Views><ReportView><GUID>v</GUID><Name>v</Name><TemplateName>{template}</TemplateName><Parameters><Parameter><Name>{name}</Name><Value>{System.Security.SecurityElement.Escape(value)}</Value></Parameter></Parameters></ReportView></Views></Report>";
                var code = "1}});alert(1);({a:{b:1";
                foreach (var item in new[] { "Gauge|gauge_options", "Gauge|gauge_colors", "Gauge|gauge_min", "Map|map_options", "Data Table|data_tables_sort_configuration", "Data Table|data_tables_fixcolleft", "Data Table|data_tables_fixcolright",
                    "Chart JS|chartjs_padding", "Chart JS|chartjs_label_threshold", "Chart JS|chartjs_label_series", "Chart JS|chartjs_label_color", "Chart Plotly|plotly_pie_hole", "Chart Echarts|echarts_pie_radius" })
                    Assert.HasCount(1, ReportCodeGuard.Check(view(item.Split('|')[0], item.Split('|')[1], code), null, ReportCodeLevel.Sql), item);
                Assert.HasCount(1, ReportCodeGuard.Check(view("Free", "text", "<img src=x onerror=alert(1)>"), null, ReportCodeLevel.Sql));
                Assert.HasCount(1, ReportCodeGuard.Check(view("Gauge", "gauge_colors", "[0.5,'red'],[1,alert(1)]"), null, ReportCodeLevel.Sql));
                Assert.HasCount(1, ReportCodeGuard.Check(view("Data Table", "data_tables_sort_configuration", "[0,'asc'],[alert(1),'asc']"), null, ReportCodeLevel.Sql));

                //Usual values, accepted at any level
                foreach (var item in new[] { "Gauge|gauge_colors|[0.5,'#a9d70b'],\n[0.75,'#f9c802'],\n[1,'#ff0000']\n", "Gauge|gauge_min|-10", "Data Table|data_tables_sort_configuration|[3,'desc'],[{LAST}-1,'asc']", "Data Table|data_tables_fixcolleft|1",
                    "Chart JS|chartjs_padding|left:0, right:10, top:0, bottom:0", "Chart JS|chartjs_label_series|1;{LAST}", "Chart JS|chartjs_label_color|rgba(0,0,0,0.5)", "Chart Plotly|plotly_pie_hole|0.4", "Chart Echarts|echarts_pie_radius|40%,70%", "Free|text|<p class=\"small\">Source: <b>INSEE</b></p>" })
                    Assert.IsEmpty(ReportCodeGuard.Check(view(item.Split('|')[0], item.Split('|')[1], item.Split('|')[2]), null, ReportCodeLevel.Metadata), item);
            }
            finally { ReportCodeGuard.ViewTemplateResolver = resolver; }
        }
    }
}
