//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Seal.AI;
using Seal.Helpers;
using Seal.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Test
{
    /// <summary>
    /// Execution of the AI tools independently of the provider: AIToolHost (tools of an agent, load_skill, errors) and concurrent calls of a shared tool configuration
    /// </summary>
    [TestClass]
    public class TestAIToolHost
    {
        static Repository _repository;

        [ClassInitialize]
        public static void Init(TestContext context)
        {
            _repository = Repository.Instance;
        }

        /// <summary>Adds a tool running <paramref name="script"/> to the repository and returns an agent having only this tool</summary>
        static AIAgentConfiguration agentWithScript(string name, string script, out AIToolConfiguration tool, out string scriptPath)
        {
            scriptPath = Path.Combine(Path.GetTempPath(), $"seal_test_{name}_{Guid.NewGuid():N}.cshtml");
            File.WriteAllText(scriptPath, script);
            tool = new AIToolConfiguration() { Name = name, Description = "Test tool", ExecutionScriptFile = scriptPath };
            _repository.AIConfiguration.AITools.Add(tool);
            return new AIAgentConfiguration() { Name = "Test agent", ToolGUIDs = new List<string>() { tool.GUID } };
        }

        static void removeScript(AIToolConfiguration tool, string scriptPath)
        {
            _repository.AIConfiguration.AITools.Remove(tool);
            File.Delete(scriptPath);
        }

        [TestMethod]
        public void ConcurrentCallsOfSameTool()
        {
            //The script reads its call after a pause: with a shared CurrentToolCall, a concurrent call would replace it
            var agent = agentWithScript("test_echo", "@{ Seal.AI.AIToolConfiguration tool = Model; var arguments = tool.CurrentToolCall.Arguments; System.Threading.Thread.Sleep(50); tool.ExecResult = arguments + \"|\" + tool.CurrentToolCall.Arguments; }", out var tool, out var scriptPath);
            try
            {
                tool.Execute(new AIToolCall() { Arguments = "warmup" }); //compilation
                var results = new string[20];
                Parallel.For(0, results.Length, new ParallelOptions() { MaxDegreeOfParallelism = 10 }, i =>
                {
                    results[i] = tool.Execute(new AIToolCall() { Arguments = "call" + i });
                });
                for (int i = 0; i < results.Length; i++) Assert.AreEqual($"call{i}|call{i}", results[i]);
                Assert.IsNull(tool.CurrentToolCall, "the shared configuration must not keep the call");
                Assert.IsNull(tool.ExecResult, "the shared configuration must not keep the result");
            }
            finally
            {
                removeScript(tool, scriptPath);
            }
        }

        [TestMethod]
        public void ProgressLabelsTranslatedByTheProduct()
        {
            //The progress labels of the built-in tools and skills are translated by Translations.xlsx (product), not by the repository translations:
            //a repository having its own RepositoryTranslations (e.g. Open Data) still shows them in French
            Assert.IsFalse(_repository.RepositoryTranslations.Keys.Any(k => k.StartsWith("AIToolProgress\r")), "AIToolProgress must not be in RepositoryTranslations.xlsx");
            var labels = _repository.AIConfiguration.AITools.Select(t => t.ProgressLabel)
                .Concat(_repository.AIConfiguration.AISkills.Select(s => s.ProgressLabel))
                .Where(l => !string.IsNullOrWhiteSpace(l) && l.All(c => c < 128)) //a label written directly in French is not translated
                .Distinct().ToList();
            Assert.IsTrue(labels.Count > 40);
            foreach (var label in labels) Assert.AreNotEqual(label, _repository.TranslateAIProgress("fr", label), $"No French translation for the progress label '{label}'");
            Assert.AreEqual("Récupération du dossier courant", _repository.TranslateAIProgress("fr", "Getting the current folder"));
            Assert.AreEqual("Getting the current folder", _repository.TranslateAIProgress("en", "Getting the current folder"));
        }

        [TestMethod]
        public void SkillProgressiveDisclosure()
        {
            //An agent having a skill that unlocks a tool not in its base tools
            var agent = _repository.AIConfiguration.AIAgents.FirstOrDefault(a => a.IsEnabled && a.GetSkillConfigurations().Any(s => s.GetToolConfigurations().Any(t => !a.ToolGUIDs.Contains(t.GUID))));
            Assert.IsNotNull(agent, "no agent with a skill unlocking a tool");
            var skill = agent.GetSkillConfigurations().First(s => s.GetToolConfigurations().Any(t => !agent.ToolGUIDs.Contains(t.GUID)));
            var skillTool = skill.GetToolConfigurations().First(t => !agent.ToolGUIDs.Contains(t.GUID));

            var host = new AIToolHost(agent);
            Assert.IsTrue(host.HasTools);
            var tools = host.GetTools();
            Assert.IsTrue(tools.Any(t => t.Name == AIToolHost.LoadSkillToolName));
            Assert.IsFalse(tools.Any(t => t.Name == skillTool.Name), $"'{skillTool.Name}' must not be active before the skill is loaded");

            //Tool of a skill not loaded: actionable error, never an empty result
            var result = host.Execute(new AIToolCall() { Name = skillTool.Name, Arguments = "{}" });
            StringAssert.StartsWith(result.Text, "Error:");
            StringAssert.Contains(result.Text, AIToolHost.LoadSkillToolName);
            Assert.IsFalse(result.IsSkillLoad);

            //Load the skill: instructions returned and tool unlocked
            var loadCall = new AIToolCall() { Name = AIToolHost.LoadSkillToolName, Arguments = "{\"skill_name\":\"" + skill.Name + "\"}" };
            result = host.Execute(loadCall);
            Assert.IsTrue(result.IsSkillLoad);
            Assert.IsTrue(result.ToolsChanged);
            Assert.IsFalse(string.IsNullOrWhiteSpace(result.Text));
            Assert.IsTrue(host.LoadedSkills.Contains(skill.Name));
            Assert.IsTrue(host.GetTools().Any(t => t.Name == skillTool.Name));

            //Loaded again: same instructions, no new tools
            result = host.Execute(loadCall);
            Assert.IsFalse(result.ToolsChanged);

            //Unknown skill
            result = host.Execute(new AIToolCall() { Name = AIToolHost.LoadSkillToolName, Arguments = "{\"skill_name\":\"no-such-skill\"}" });
            StringAssert.StartsWith(result.Text, "Unknown skill 'no-such-skill'");

            //A skill activated for a resumed conversation
            var resumed = new AIToolHost(agent);
            Assert.IsTrue(resumed.ActivateSkill(skill.Name));
            Assert.IsFalse(resumed.ActivateSkill(skill.Name));
            Assert.IsTrue(resumed.GetTools().Any(t => t.Name == skillTool.Name));
        }

        [TestMethod]
        public void OutputFolderPathTraversalRejected()
        {
            //report_configure_output: a folder path with '..' must not escape the personal or reports folder (the folder is created at execution)
            var tool = _repository.AIConfiguration.AITools.First(t => t.Name == "report_configure_output");
            var user = new SecurityUser(_repository.Security) { WebUserName = "test_traversal" };
            user.SecurityGroups.Add(_repository.Security.Groups.First(g => g.Name == "Developers"));
            user.SetFolders();
            var personalRoot = _repository.GetPersonalFolder(user);
            Directory.CreateDirectory(personalRoot);
            var reportName = $"seal_test_output_{Guid.NewGuid():N}.srex";
            var reportPath = Path.Combine(personalRoot, reportName);
            File.Copy(Path.Combine(_repository.ReportsFolder, "System", "Tests", "TST010 Data Sources integrity.srex"), reportPath);
            try
            {
                string configure(string folderPath) => tool.Execute(new AIToolCall()
                {
                    Name = tool.Name,
                    SecurityContext = user,
                    Arguments = System.Text.Json.JsonSerializer.Serialize(new { path = Path.Combine("Personal", reportName), folder_path = folderPath, file_name = "out", output_format = "HTML" })
                });

                foreach (var folderPath in new[] { @"Personal\..\..\Reports\System", "Personal/../../Reports/System", @"Reports\..\Settings", @"Personal\sub\..\..\x" })
                {
                    var result = configure(folderPath);
                    StringAssert.StartsWith(result, "Error:", $"'{folderPath}' accepted: {result}");
                    StringAssert.Contains(result, "'..'");
                }
                Assert.IsFalse(File.ReadAllText(reportPath).Contains(".."), "no traversal path stored in the report");

                //A sub-folder of the personal folder is still accepted
                var ok = configure(@"Personal\Results");
                Assert.IsFalse(ok.StartsWith("Error:"), ok);
                StringAssert.Contains(File.ReadAllText(reportPath), Repository.SealPersonalRepositoryKeyword);
            }
            finally
            {
                File.Delete(reportPath);
            }
        }

        [TestMethod]
        public void ToolContextAndErrors()
        {
            var agent = agentWithScript("test_context", "@{ Seal.AI.AIToolConfiguration tool = Model; if (tool.CurrentToolCall.Arguments == \"crash\") { throw new System.Exception(\"script failure\"); } tool.ExecResult = (tool.CurrentToolCall.SecurityContext?.WebUserName == \"test_user\" && tool.CurrentToolCall.AgentConfiguration?.Name == \"Test agent\" ? \"context\" : \"no context\") + \"|\" + new string('x', 300000); }", out var tool, out var scriptPath);
            try
            {
                var user = new SecurityUser(_repository.Security) { WebUserName = "test_user" };
                var host = new AIToolHost(agent) { SecurityContext = user };
                Assert.IsFalse(host.GetTools().Any(t => t.Name == AIToolHost.LoadSkillToolName), "no load_skill without skills");

                //The security context and the agent of the host are given to the call, the result is truncated
                var result = host.Execute(new AIToolCall() { Name = "test_context", Arguments = "ok" });
                StringAssert.StartsWith(result.Text, "context|");
                StringAssert.Contains(result.Text, "[Result truncated:");
                Assert.IsTrue(result.Text.Length < 300000);

                //A script failure becomes an error text
                result = host.Execute(new AIToolCall() { Name = "test_context", Arguments = "crash" });
                StringAssert.StartsWith(result.Text, "Error: tool 'test_context' failed: script failure");
                Assert.IsNotNull(result.Error);
            }
            finally
            {
                removeScript(tool, scriptPath);
            }
        }

        [TestMethod]
        public void CreateFromSqlColumnTitlesAndFormats()
        {
            //report_create_from_sql: titles and formats of the columns, and warnings when they are missing (raw SQL names, decimals hidden, years with a separator)
            var tool = _repository.AIConfiguration.AITools.First(t => t.Name == "report_create_from_sql");
            var user = new SecurityUser(_repository.Security) { WebUserName = "test_sql_columns" };
            user.SecurityGroups.Add(_repository.Security.Groups.First(g => g.Name == "Developers"));
            user.SetFolders();
            var personalRoot = _repository.GetPersonalFolder(user);
            Directory.CreateDirectory(personalRoot);
            var reportName = $"seal_test_sql_{Guid.NewGuid():N}.srex";
            var reportPath = Path.Combine(personalRoot, reportName);
            const string sql = "SELECT ProductName AS productname, UnitPrice AS unitprice, 2000 + CategoryID AS salesyear FROM Products";
            string create(object columns, bool overwrite) => tool.Execute(new AIToolCall()
            {
                Name = tool.Name,
                SecurityContext = user,
                Arguments = System.Text.Json.JsonSerializer.Serialize(new { path = Path.Combine("Personal", reportName), display_name = "Test", source_guid = "52833575-11ae-4b7d-8b5e-0f9b29d1267a", sql, columns, overwrite })
            });
            try
            {
                //An unknown column or an invalid format: nothing is saved
                var result = create(new[] { new { name = "NoColumn", title = "x", format = "N2" } }, false);
                StringAssert.StartsWith(result, "Error:");
                StringAssert.Contains(result, "'NoColumn'");
                result = create(new[] { new { name = "UnitPrice", title = "x", format = "N2'+alert(1)" } }, false);
                StringAssert.StartsWith(result, "Error: invalid format");
                Assert.IsFalse(File.Exists(reportPath));

                //Without columns: the report is created with the warnings
                result = create(null, false);
                StringAssert.StartsWith(result, "Created:", result);
                StringAssert.Contains(result, "no title given", result);
                StringAssert.Contains(result, "decimals are hidden", result);
                StringAssert.Contains(result, "look like years", result);

                //With the columns, as an array then as a JSON text: titles and formats applied, no warning
                var columns = new[]
                {
                    new { name = "ProductName", title = "Nom du produit", format = (string)null },
                    new { name = "UnitPrice", title = "Prix unitaire (€)", format = "N2" },
                    new { name = "SalesYear", title = "Année", format = "0" },
                };
                foreach (var value in new object[] { columns, System.Text.Json.JsonSerializer.Serialize(columns) })
                {
                    result = create(value, true);
                    StringAssert.StartsWith(result, "Created:", result);
                    Assert.IsFalse(result.Contains("TEST WARNING") || result.Contains("TEST FAILED"), result);
                    var elements = Report.LoadFromFile(reportPath, _repository).Models[0].Elements;
                    CollectionAssert.AreEqual(new[] { "Nom du produit", "Prix unitaire (€)", "Année" }, elements.Select(i => i.DisplayNameEl).ToArray());
                    CollectionAssert.AreEqual(new[] { "N2", "0" }, elements.Skip(1).Select(i => i.FormatEl).ToArray());
                }
            }
            finally
            {
                if (File.Exists(reportPath)) File.Delete(reportPath);
            }
        }

        [TestMethod]
        public void ScheduleToolChecksTheReportCode()
        {
            //A name starting with '@' is a Razor script: refused below the Scripts level, before any task is created
            var tool = _repository.AIConfiguration.AITools.First(t => t.Name == "report_configure_schedule");
            var group = (SecurityGroup)Helper.Clone(_repository.Security.Groups.First(g => g.Name == "Developers"));
            group.ReportCodeLevel = ReportCodeLevel.Metadata;
            var user = new SecurityUser(_repository.Security) { WebUserName = "test_schedule" };
            user.SecurityGroups.Add(group);
            user.SetFolders();
            var personalRoot = _repository.GetPersonalFolder(user);
            Directory.CreateDirectory(personalRoot);
            var reportName = $"seal_test_schedule_{Guid.NewGuid():N}.srex";
            var reportPath = Path.Combine(personalRoot, reportName);
            //A schedule of the report, with its own GUID: the schedule of the sample is not concerned
            var scheduleGUID = Guid.NewGuid().ToString();
            File.WriteAllText(reportPath, File.ReadAllText(Path.Combine(_repository.ReportsFolder, "Samples", "07-Outputs and schedules.srex")).Replace("d1c18793-8af6-4099-8aee-1243297b7739", scheduleGUID));
            try
            {
                var before = File.ReadAllText(reportPath);
                var result = tool.Execute(new AIToolCall()
                {
                    Name = tool.Name,
                    SecurityContext = user,
                    Arguments = System.Text.Json.JsonSerializer.Serialize(new { path = reportName, type = "daily", start_datetime = "2030-01-01T07:00:00", schedule_guid = scheduleGUID, schedule_name = "@{ }" })
                });
                StringAssert.Contains(result, "requires the Scripts level");
                Assert.AreEqual(before, File.ReadAllText(reportPath));
            }
            finally
            {
                File.Delete(reportPath);
                if (!Directory.EnumerateFileSystemEntries(personalRoot).Any()) Directory.Delete(personalRoot);
            }
        }
    }
}
