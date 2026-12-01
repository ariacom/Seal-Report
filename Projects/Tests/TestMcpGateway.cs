//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Seal.AI;
using Seal.Model;
using System;
using System.IO;
using System.Linq;

namespace Test
{
    /// <summary>
    /// MCP server independent of the transport: access tokens, authentication of a request, agents of the MCP channel, limit of the calls
    /// </summary>
    [TestClass]
    public class TestMcpGateway
    {
        static Repository _repository;
        static string _folder;
        static SecurityLogin _login;
        static SecurityGroup _group;

        [ClassInitialize]
        public static void Init(TestContext context)
        {
            _repository = Repository.Instance;
            _folder = Path.Combine(Path.GetTempPath(), "seal_test_mcp_" + Guid.NewGuid().ToString("N"));
            McpGateway.TokenStore = new McpFileTokenStore(_folder);
            //A login of a group having AI agents, authenticated by the Basic Authentication provider
            _group = _repository.Security.Groups.First(g => g.AgentGUIDs.Count > 0);
            _login = new SecurityLogin() { Id = "mcp_test_user", GroupIds = new System.Collections.Generic.List<string>() { _group.GUID } };
            _repository.Security.Logins.Add(_login);
        }

        [ClassCleanup]
        public static void Cleanup()
        {
            _repository.Security.Logins.Remove(_login);
            _repository.AIConfiguration.McpServerEnabled = false;
            McpGateway.TokenStore = null;
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [TestMethod]
        public void TokenStore()
        {
            var store = new McpFileTokenStore(Path.Combine(_folder, "store"));
            var token = store.Create("someone", "Claude Code", DateTime.Now.AddDays(30), out var clear);
            StringAssert.StartsWith(clear, McpFileTokenStore.TokenPrefix);
            Assert.IsFalse(File.ReadAllText(Directory.GetFiles(Path.Combine(_folder, "store")).Single()).Contains(clear), "the clear token must not be stored");

            Assert.AreEqual(token.Id, store.Find(clear)?.Id);
            Assert.IsNull(store.Find(clear + "x"));
            Assert.IsNull(store.Find("not a token"));
            Assert.AreEqual(1, store.GetUserTokens("SOMEONE").Count, "user names are not case sensitive");
            Assert.AreEqual(0, store.GetUserTokens("other").Count);
            store.Create("other", "Copilot", DateTime.Now.AddDays(30), out _);
            Assert.AreEqual(2, store.GetAllTokens().Count, "inventory of the tokens of all the users");
            Assert.AreEqual(1, store.GetUserTokens("other").Count);

            //Validity: expiration and inactivity
            var now = DateTime.Now;
            Assert.IsNull(token.CheckValidity(now, 0));
            Assert.IsNotNull(token.CheckValidity(now.AddDays(31), 0));
            Assert.IsNotNull(token.CheckValidity(now.AddDays(11), 10));
            store.Touch(token, now.AddDays(5));
            Assert.AreEqual(now.AddDays(5), store.Find(clear).LastUse, "first use written");
            Assert.IsNull(store.Find(clear).CheckValidity(now.AddDays(11), 10));
            store.Touch(token, now.AddDays(5).AddMinutes(1));
            Assert.AreEqual(now.AddDays(5), store.Find(clear).LastUse, "a use within the write interval is kept in memory");

            //Revocation by the owner only
            Assert.IsFalse(store.Revoke("other", token.Id));
            Assert.IsTrue(store.Revoke("someone", token.Id));
            Assert.IsNull(store.Find(clear));
            store.Touch(token, now.AddDays(6));
            Assert.IsNull(store.Find(clear), "a revoked token is not written again");
        }

        [TestMethod]
        public void AgentSlug()
        {
            Assert.AreEqual("report-designer", McpGateway.GetAgentSlug(new AIAgentConfiguration() { Name = "Report Designer" }));
            Assert.AreEqual("schedule-output", McpGateway.GetAgentSlug(new AIAgentConfiguration() { Name = "Schedule & Output" }));
            Assert.AreEqual("donnees-ete", McpGateway.GetAgentSlug(new AIAgentConfiguration() { Name = " Données été " }));
        }

        [TestMethod]
        public void AuthenticateRequest()
        {
            var agent = _repository.AIConfiguration.AIAgents.First(a => _group.AgentGUIDs.Contains(a.GUID) && a.IsEnabled);
            var slug = McpGateway.GetAgentSlug(agent);
            var channel = agent.Channel;
            var token = McpGateway.TokenStore.Create(_login.Id, "test", DateTime.Now.AddDays(1), out var clear);
            try
            {
                //Server not enabled: not found
                _repository.AIConfiguration.McpServerEnabled = false;
                Assert.IsNull(McpGateway.Authenticate("Bearer " + clear, slug, null, out var error, out var unauthorized));
                Assert.IsFalse(unauthorized);
                _repository.AIConfiguration.McpServerEnabled = true;

                //No token, invalid token
                Assert.IsNull(McpGateway.Authenticate(null, slug, null, out error, out unauthorized));
                Assert.IsTrue(unauthorized);
                Assert.IsNull(McpGateway.Authenticate("Bearer " + clear + "x", slug, null, out error, out unauthorized));
                Assert.IsTrue(unauthorized);

                //Valid token: user loaded from his name without password, with the groups of his login
                agent.Channel = AIAgentChannel.WebAndMcp;
                var context = McpGateway.Authenticate("Bearer " + clear, slug, "10.0.0.1", out error, out unauthorized, "claude-code/2.1");
                Assert.IsNotNull(context?.Agent, error);
                Assert.AreEqual("10.0.0.1", context.ClientAddress);
                Assert.AreEqual("claude-code/2.1", context.ClientApplication, "client audited with the tool calls");
                Assert.AreEqual(agent.GUID, context.Agent.GUID);
                Assert.IsTrue(context.User.SecurityGroups.Contains(_group));
                Assert.IsTrue(context.User.ForSchedule);

                //Unknown agent, agent served only on the web chat: not found
                Assert.IsNull(McpGateway.Authenticate("Bearer " + clear, "no-such-agent", null, out error, out unauthorized)?.Agent);
                Assert.IsFalse(unauthorized);
                agent.Channel = AIAgentChannel.Web;
                Assert.IsNull(McpGateway.Authenticate("Bearer " + clear, slug, null, out error, out unauthorized)?.Agent);
                Assert.IsFalse(context.User.McpAgentConfigurations.Contains(agent));
                Assert.IsTrue(context.User.AgentConfigurations.Contains(agent));
                agent.Channel = AIAgentChannel.Mcp;
                Assert.IsNotNull(McpGateway.Authenticate("Bearer " + clear, slug, null, out error, out unauthorized)?.Agent);
                Assert.IsFalse(context.User.AgentConfigurations.Contains(agent), "an agent of the MCP channel is not in the web chat");

                //Group without MCP access: no MCP agent, the web chat keeps the agent
                agent.Channel = AIAgentChannel.WebAndMcp;
                _group.McpAccess = false;
                try
                {
                    Assert.IsNull(McpGateway.Authenticate("Bearer " + clear, slug, null, out error, out unauthorized)?.Agent);
                    Assert.AreEqual(0, context.User.McpAgentConfigurations.Count);
                    Assert.IsTrue(context.User.AgentConfigurations.Contains(agent));
                }
                finally
                {
                    _group.McpAccess = true;
                    agent.Channel = AIAgentChannel.Mcp;
                }

                //Login removed from the group: refused even with a valid token
                _login.GroupIds.Clear();
                Assert.IsNull(McpGateway.Authenticate("Bearer " + clear, slug, null, out error, out unauthorized));
                Assert.IsTrue(unauthorized, error);
                _login.GroupIds.Add(_group.GUID);

                //Instructions and tools: all the tools of the agent and of its skills
                agent.Channel = AIAgentChannel.WebAndMcp;
                context = McpGateway.Authenticate("Bearer " + clear, slug, null, out error, out unauthorized);
                StringAssert.Contains(McpGateway.GetInstructions(context), "Seal Report MCP server");
                var tools = McpGateway.GetToolHost(context).GetTools();
                var skillTools = agent.GetSkillConfigurations().SelectMany(s => s.GetToolConfigurations()).Where(t => !agent.ToolGUIDs.Contains(t.GUID)).ToList();
                //A tool of a skill is listed upfront: its description starts with what it does and ends with the name of its skill, without instructions to the model
                foreach (var t in skillTools) Assert.IsTrue(tools.Any(i => i.Name == t.Name && i.Description.Contains("Part of the skill") && !i.Description.StartsWith("Part of the skill") && !i.Description.Contains("follow its instructions")), $"tool '{t.Name}' missing");
                if (agent.GetSkillConfigurations().Count > 0) Assert.IsTrue(tools.Any(t => t.Name == AIToolHost.LoadSkillToolName));

                //Long system prompt: the instructions are an extract under the limit of the clients, the complete prompt is returned by load_skill('instructions')
                var host = McpGateway.GetToolHost(context);
                var fullPrompt = AIAgent.CreateWithoutProvider(context.Agent, context.User).SystemPrompt;
                StringAssert.Contains(host.GetTools().First(t => t.Name == AIToolHost.LoadSkillToolName).ParametersSchema, AIToolHost.InstructionsSkillName);
                var loaded = host.Execute(new AIToolCall() { Name = AIToolHost.LoadSkillToolName, Arguments = "{\"skill_name\":\"instructions\"}" });
                Assert.IsTrue(loaded.IsSkillLoad);
                Assert.AreEqual(fullPrompt + "\r\n\r\n" + McpGateway.McpRenderingInstructions, loaded.Text);
                //The tags of the web chat are refused by the server instructions and after each skill loaded
                StringAssert.Contains(McpGateway.GetInstructions(context), McpGateway.McpRenderingInstructions);
                if (agent.GetSkillConfigurations().Count > 0)
                {
                    var skillLoaded = host.Execute(new AIToolCall() { Name = AIToolHost.LoadSkillToolName, Arguments = "{\"skill_name\":\"" + agent.GetSkillConfigurations()[0].Name + "\"}" });
                    Assert.IsTrue(skillLoaded.Text.EndsWith(McpGateway.McpRenderingInstructions), skillLoaded.Text);
                }
                var maxLength = McpGateway.McpInstructionsMaxLength;
                try
                {
                    McpGateway.McpInstructionsMaxLength = 1000;
                    var instructions = McpGateway.GetInstructions(context);
                    if (fullPrompt.Length > 1000)
                    {
                        Assert.IsTrue(instructions.Length <= 1000, $"instructions of {instructions.Length} characters");
                        Assert.IsTrue(instructions.StartsWith("IMPORTANT"), instructions);
                    }
                    StringAssert.Contains(instructions, "Seal Report MCP server");
                }
                finally
                {
                    McpGateway.McpInstructionsMaxLength = maxLength;
                }
            }
            finally
            {
                agent.Channel = channel;
                McpGateway.TokenStore.Revoke(_login.Id, token.Id);
            }
        }

        [TestMethod]
        public void ToolAccess()
        {
            //Every tool of the configuration declares its effect (published as MCP tool annotations)
            var unspecified = _repository.AIConfiguration.AITools.Where(t => t.Access == AIToolAccess.Unspecified).Select(t => t.Name).ToList();
            Assert.AreEqual(0, unspecified.Count, "tools without access: " + string.Join(", ", unspecified));
            Assert.AreEqual(AIToolAccess.ReadOnly, _repository.AIConfiguration.AITools.First(t => t.Name == "report_list").ToAITool().Access);
            Assert.AreEqual(AIToolAccess.Destructive, _repository.AIConfiguration.AITools.First(t => t.Name == "file_manage").ToAITool().Access);
        }

        [TestMethod]
        public void ToolTitles()
        {
            //Every tool of the configuration has a title (required by the Claude connectors directory), translated in the culture of the user
            var untitled = _repository.AIConfiguration.AITools.Where(t => string.IsNullOrWhiteSpace(t.Title)).Select(t => t.Name).ToList();
            Assert.AreEqual(0, untitled.Count, "tools without title: " + string.Join(", ", untitled));
            Assert.AreEqual("Report list", AIToolConfiguration.GetDefaultTitle("report_list"));

            var agent = _repository.AIConfiguration.AIAgents.First(a => a.IsEnabled && new AIToolHost(a).GetTools().Any(t => t.Name == "report_list"));
            var tools = new AIToolHost(agent).GetTools();
            Assert.IsTrue(tools.All(t => !string.IsNullOrWhiteSpace(t.Title)), "every tool sent to the clients has a title");
            Assert.AreEqual("List the reports", tools.First(t => t.Name == "report_list").Title);
            var french = new AIToolHost(agent) { Culture = "fr" }.GetTools();
            Assert.AreEqual("Lister les rapports", french.First(t => t.Name == "report_list").Title);
            if (french.Any(t => t.Name == AIToolHost.LoadSkillToolName)) Assert.AreEqual("Charger une compétence", french.First(t => t.Name == AIToolHost.LoadSkillToolName).Title);
        }

        [TestMethod]
        public void ServerIdentity()
        {
            //Title, web site and icons of the MCP server of an agent shown by the clients
            var config = _repository.AIConfiguration;
            var website = config.McpWebsiteUrl;
            var icons = config.McpIconUrls;
            try
            {
                var agent = config.AIAgents.First(a => a.IsEnabled);
                Assert.AreEqual(McpOAuth.GetResourceName(agent.Name, _repository.Configuration.WebProductName), McpGateway.GetServerTitle(agent));

                //Defaults: the public base URL and the icon of the Web Report Server
                config.McpWebsiteUrl = "";
                config.McpIconUrls = "";
                Assert.AreEqual("https://reports.test/seal/", McpGateway.GetWebsiteUrl("https://reports.test/seal"));
                var result = McpGateway.GetIcons("https://reports.test/seal/");
                Assert.AreEqual(1, result.Count);
                Assert.AreEqual("https://reports.test/seal/img/faviconWebServer.ico", result[0].Source);
                Assert.AreEqual("image/x-icon", result[0].MimeType);

                //Configured values: one icon per line, type from the extension
                config.McpWebsiteUrl = "https://www.test.org/";
                config.McpIconUrls = "https://www.test.org/logo.svg\r\n\r\n https://www.test.org/icon.png?v=2 \nhttps://www.test.org/icon";
                Assert.AreEqual("https://www.test.org/", McpGateway.GetWebsiteUrl("https://reports.test/seal"));
                result = McpGateway.GetIcons("https://reports.test/seal");
                CollectionAssert.AreEqual(new[] { "https://www.test.org/logo.svg", "https://www.test.org/icon.png?v=2", "https://www.test.org/icon" }, result.Select(i => i.Source).ToArray());
                CollectionAssert.AreEqual(new[] { "image/svg+xml", "image/png", null }, result.Select(i => i.MimeType).ToArray());
            }
            finally
            {
                config.McpWebsiteUrl = website;
                config.McpIconUrls = icons;
            }
        }

        [TestMethod]
        public void ToolContext()
        {
            //MCP: the description of the data of the agent ends the descriptions of its own read-only tools only (not the tools of its skills, not the tools that write)
            const string context = "Test data context: sales by country.";
            var agent = _repository.AIConfiguration.AIAgents.First(a => a.IsEnabled && a.GetSkillConfigurations().Count > 0
                && a.GetToolConfigurations().Any(t => t.Access == AIToolAccess.ReadOnly) && a.GetToolConfigurations().Any(t => t.Access != AIToolAccess.ReadOnly));
            var own = agent.GetToolConfigurations().Select(t => t.Name).ToList();
            var host = new AIToolHost(agent) { ToolContext = context };
            host.ActivateAllTools();
            var tools = host.GetTools();
            foreach (var t in tools)
            {
                var expected = own.Contains(t.Name) && t.Access == AIToolAccess.ReadOnly;
                Assert.AreEqual(expected, t.Description.EndsWith(context), $"tool '{t.Name}'");
            }
            Assert.IsTrue(tools.Any(t => t.Description.EndsWith(context)));

            //Web chat: no context
            Assert.IsFalse(new AIToolHost(agent).GetTools().Any(t => t.Description.Contains(context)));
        }

        [TestMethod]
        public void PromptsAndResources()
        {
            Assert.AreEqual("seal://report/Reports/Sales/my%20report.srex", McpGateway.GetReportResourceUri(@"Reports\Sales\my report.srex"));

            //Agent of the group having the most tools describing the resources
            var agent = _repository.AIConfiguration.AIAgents.Where(a => _group.AgentGUIDs.Contains(a.GUID) && a.IsEnabled)
                .OrderByDescending(a => new AIToolHost(a).GetTools().Count(t => t.Name == McpGateway.ReportResourceTool || t.Name == McpGateway.SourceResourceTool))
                .First();
            var channel = agent.Channel;
            var serverEnabled = _repository.AIConfiguration.McpServerEnabled;
            var token = McpGateway.TokenStore.Create(_login.Id, "test", DateTime.Now.AddDays(1), out var clear);
            try
            {
                _repository.AIConfiguration.McpServerEnabled = true;
                agent.Channel = AIAgentChannel.WebAndMcp;
                var context = McpGateway.Authenticate("Bearer " + clear, McpGateway.GetAgentSlug(agent), null, out var error, out _);
                Assert.IsNotNull(context?.Agent, error);

                //Annotations: the built-in load_skill only reads
                var tools = McpGateway.GetToolHost(context).GetTools();
                if (agent.GetSkillConfigurations().Count > 0) Assert.AreEqual(AIToolAccess.ReadOnly, tools.First(t => t.Name == AIToolHost.LoadSkillToolName).Access);

                //Prompts: the sample prompts of the agent
                var prompts = McpGateway.GetPrompts(context);
                Assert.AreEqual(AIAgent.CreateWithoutProvider(agent, context.User).GetSamplePrompts().Count(p => !string.IsNullOrWhiteSpace(p)), prompts.Count);
                for (int i = 0; i < prompts.Count; i++) Assert.AreEqual("sample-" + (i + 1), prompts[i].Name);

                //Resources: reports and data sources described by the tools of the agent
                var names = tools.Select(t => t.Name).ToList();
                var templates = McpGateway.GetResourceTemplates(context);
                Assert.AreEqual(names.Contains(McpGateway.ReportResourceTool), templates.Any(t => t.UriTemplate.StartsWith(McpGateway.ReportResourcePrefix)));
                Assert.AreEqual(names.Contains(McpGateway.SourceResourceTool), templates.Any(t => t.UriTemplate.StartsWith(McpGateway.SourceResourcePrefix)));
                var resources = McpGateway.GetResources(context);
                Assert.IsTrue(resources.Count <= McpGateway.MaxReportResources + _repository.Sources.Count);
                var report = resources.FirstOrDefault(r => r.Uri.StartsWith(McpGateway.ReportResourcePrefix));
                if (names.Contains(McpGateway.ReportResourceTool))
                {
                    Assert.IsNotNull(report, "the reports of the user are listed");
                    var result = McpGateway.ReadResource(context, report.Uri, out error);
                    Assert.IsNotNull(result, error);
                    Assert.IsFalse(McpGateway.IsError(result), result.Text);
                }
                var source = resources.FirstOrDefault(r => r.Uri.StartsWith(McpGateway.SourceResourcePrefix));
                if (source != null)
                {
                    var result = McpGateway.ReadResource(context, source.Uri, out error);
                    Assert.IsFalse(McpGateway.IsError(result), result.Text);
                }
                Assert.IsNull(McpGateway.ReadResource(context, "seal://other/x", out error));
                Assert.IsNotNull(error);
            }
            finally
            {
                agent.Channel = channel;
                _repository.AIConfiguration.McpServerEnabled = serverEnabled;
                McpGateway.TokenStore.Revoke(_login.Id, token.Id);
            }
        }

        [TestMethod]
        public void UserLimits()
        {
            var agent = _repository.AIConfiguration.AIAgents.First(a => _group.AgentGUIDs.Contains(a.GUID) && a.IsEnabled);
            var channel = agent.Channel;
            var serverEnabled = _repository.AIConfiguration.McpServerEnabled;
            var token = McpGateway.TokenStore.Create(_login.Id, "test", DateTime.Now.AddDays(1), out var clear);
            try
            {
                _repository.AIConfiguration.McpServerEnabled = true;
                agent.Channel = AIAgentChannel.WebAndMcp;
                var context = McpGateway.Authenticate("Bearer " + clear, McpGateway.GetAgentSlug(agent), null, out var error, out _);
                Assert.IsNotNull(context?.Agent, error);

                //Limit set by the Security Provider: the tool is not executed and not counted
                var calls = new System.Collections.Generic.List<string>();
                context.User.CheckMcpCall = tool => tool == "refused_tool" ? "The limit of 500 calls per day is reached." : null;
                context.User.OnMcpCall = (tool, isError) => calls.Add(tool + ":" + isError);
                var result = McpGateway.ExecuteTool(context, "refused_tool", "{}");
                Assert.IsTrue(McpGateway.IsError(result));
                StringAssert.Contains(result.Text, "The limit of 500 calls per day is reached.");
                Assert.AreEqual(0, calls.Count);

                //Executed call notified, here with an error (unknown tool)
                McpGateway.ExecuteTool(context, "no_such_tool", "{}");
                CollectionAssert.AreEqual(new[] { "no_such_tool:True" }, calls);

                //Error of the check script: refused
                context.User.CheckMcpCall = tool => throw new Exception("database down");
                Assert.IsTrue(McpGateway.IsError(McpGateway.ExecuteTool(context, "no_such_tool", "{}")));
                Assert.AreEqual(1, calls.Count);
            }
            finally
            {
                agent.Channel = channel;
                _repository.AIConfiguration.McpServerEnabled = serverEnabled;
                McpGateway.TokenStore.Revoke(_login.Id, token.Id);
            }
        }

        [TestMethod]
        public void ToolCallLog()
        {
            var result = new AIToolHostResult() { Text = "0123456789" };
            var log = McpGateway.GetToolCallLog("report_list", "{\"a\":1}", result, 4, "someone", "Agent", "client/1", "abc123", 2);
            StringAssert.StartsWith(log, "****** MCP Tool Call report_list\r\n");
            StringAssert.Contains(log, "User: 'someone'; Agent: 'Agent'; Client: 'client/1'; Conversation: 'abc123'; Duration: 2 s; Result: 10 chars");
            StringAssert.Contains(log, "{\"a\":1}");
            StringAssert.Contains(log, "Reply (first 4 chars):\r\n0123");
            Assert.IsFalse(log.Contains("01234"), "result truncated");

            log = McpGateway.GetToolCallLog("report_list", "{}", result, 0, "someone", "Agent", "client/1", "abc123", 2);
            StringAssert.EndsWith(log, "Reply:\r\n0123456789");
            log = McpGateway.GetToolCallLog("report_list", "{}", result, 10, "someone", "Agent", "client/1", "abc123", 2);
            StringAssert.EndsWith(log, "Reply:\r\n0123456789");
            log = McpGateway.GetToolCallLog("report_list", "{}", new AIToolHostResult(), 4, "someone", "Agent", null, "abc123", 2);
            StringAssert.EndsWith(log, "Reply:\r\n");
        }

        [TestMethod]
        public void LogConversation()
        {
            var now = DateTime.Now;
            var user = "log_" + Guid.NewGuid().ToString("N");
            var first = McpGateway.GetLogConversationId(user, "client", now);
            var gap = McpGateway.McpLogConversationGapMinutes;
            Assert.AreEqual(first, McpGateway.GetLogConversationId(user, "client", now.AddMinutes(gap - 1)));
            Assert.AreEqual(first, McpGateway.GetLogConversationId(user, "client", now.AddMinutes(2 * gap - 2)), "the gap is counted from the last call");
            Assert.AreNotEqual(first, McpGateway.GetLogConversationId(user, "other client", now), "one conversation per client");
            Assert.AreNotEqual(first, McpGateway.GetLogConversationId("other_" + user, "client", now), "one conversation per user");
            Assert.AreNotEqual(first, McpGateway.GetLogConversationId(user, "client", now.AddMinutes(3 * gap - 2)), "a new conversation after the gap");
        }

        [TestMethod]
        public void ToolCallLogFile()
        {
            var agent = _repository.AIConfiguration.AIAgents.First(a => a.IsEnabled && a.ToolGUIDs.Count > 0);
            var context = new McpRequestContext() { User = new SecurityUser(_repository.Security) { WebUserName = "log_" + Guid.NewGuid().ToString("N") }, Agent = agent, ClientApplication = "test" };
            var logFile = Path.Combine(_repository.LogsFolder, $"events_{DateTime.Now:yyyy_MM_dd}.txt");
            var logDays = _repository.Configuration.LogDays;
            var enabled = _repository.AIConfiguration.McpLogToolCalls;
            try
            {
                _repository.Configuration.LogDays = 1;
                _repository.AIConfiguration.McpLogToolCalls = false;
                McpGateway.ExecuteTool(context, "no_such_tool", "{\"marker\":1}");
                Assert.IsFalse(File.Exists(logFile) && File.ReadAllText(logFile).Contains(context.User.WebUserName), "nothing written by default");

                _repository.AIConfiguration.McpLogToolCalls = true;
                McpGateway.ExecuteTool(context, "no_such_tool", "{\"marker\":2}");
                var text = File.ReadAllText(logFile);
                StringAssert.Contains(text, $"User: '{context.User.WebUserName}'");
                StringAssert.Contains(text, "{\"marker\":2}");
            }
            finally
            {
                _repository.AIConfiguration.McpLogToolCalls = enabled;
                _repository.Configuration.LogDays = logDays;
            }
        }

        [TestMethod]
        public void CallRate()
        {
            var max = _repository.AIConfiguration.McpMaxCallsPerMinute;
            try
            {
                _repository.AIConfiguration.McpMaxCallsPerMinute = 3;
                var now = DateTime.Now;
                var user = "rate_" + Guid.NewGuid().ToString("N");
                for (int i = 0; i < 3; i++) Assert.IsTrue(McpGateway.CheckCallRate(user, now.AddSeconds(i)));
                Assert.IsFalse(McpGateway.CheckCallRate(user, now.AddSeconds(10)));
                Assert.IsTrue(McpGateway.CheckCallRate("other_" + user, now.AddSeconds(10)));
                Assert.IsTrue(McpGateway.CheckCallRate(user, now.AddSeconds(61)), "the first call is more than one minute old");
            }
            finally
            {
                _repository.AIConfiguration.McpMaxCallsPerMinute = max;
            }
        }
    }
}
