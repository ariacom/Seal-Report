using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ganss.Xss;
using Newtonsoft.Json;
using OpenAI.Chat;
using Seal.Helpers;
using Seal.Model;

namespace Seal.AI
{
    /// <summary>
    /// Stateful AI agent that owns a conversation history and delegates to
    /// an <see cref="IAIProvider"/> for all model calls.
    /// Initialise once per session or per conversation; call <see cref="Chat"/>
    /// for each user turn.
    /// </summary>
    public class AIAgent
    {
        /// <summary>
        /// The configuration used to build this agent.
        /// </summary>
        public AIAgentConfiguration Configuration { get; }

        private readonly IAIProvider _provider;

        // The provider used by the chat, an agent created without provider cannot chat
        IAIProvider provider => _provider ?? throw new System.Exception($"AI agent '{Configuration.Name}' has been created without provider: it cannot chat.");

        /// <summary>
        /// Full conversation history, including the system prompt (if any),
        /// all user turns, and all agent replies.
        /// Exposed so callers can inspect or serialise it.
        /// </summary>
        public List<ChatMessage> Messages { get; } = new List<ChatMessage>();

        /// <summary>
        /// Token and call usage of the last <see cref="Chat"/> exchange
        /// (summed over all model round-trips of the tool loop).
        /// </summary>
        public AIUsage LastChatUsage { get; private set; } = new AIUsage();

        /// <summary>
        /// Cumulative token and call usage of the whole conversation,
        /// including title generation. Reset by <see cref="Clear"/>.
        /// </summary>
        public AIUsage TotalUsage { get; private set; } = new AIUsage();

        /// <summary>
        /// Message of the refusal of the last <see cref="Chat"/> by the limits of the user (<see cref="SecurityUser.CheckAIChat"/>, <see cref="SecurityUser.GetAICostLimit"/>), null if the message was sent to the AI.
        /// </summary>
        public string LastChatRefusal { get; private set; }

        /// <summary>
        /// True if the last <see cref="Chat"/> was stopped because its cost reached the AI budget of the user (<see cref="SecurityUser.GetAICostLimit"/>).
        /// </summary>
        public bool LastChatCostLimitReached { get; private set; }

        /// <summary>
        /// Reply of a <see cref="Chat"/> stopped by the AI budget of the user (e.g. translated by the caller)
        /// </summary>
        public string CostLimitReply = "The AI budget is reached: the answer was interrupted.";

        /// <summary>
        /// True if the last <see cref="Chat"/> was blocked by the content filter of the AI service (<see cref="AIContentFilterException"/>): the turn was removed from the conversation.
        /// </summary>
        public bool LastChatContentFiltered { get; private set; }

        /// <summary>
        /// Reply of a <see cref="Chat"/> blocked by the content filter of the AI service (e.g. translated by the caller)
        /// </summary>
        public string ContentFilterReply = "This request was blocked by the content filter of the AI service, it cannot be answered. Rephrase it or ask another question.";

        /// <summary>Refusal when the user has an AI budget and the AI provider has no cost configured</summary>
        public const string NoCostConfiguredRefusal = "The costs of the AI provider are not configured: the AI budget of the user cannot be checked.";

        /// <summary>
        /// Title of the conversation (the saved chat session name).
        /// Null until the chat is saved or loaded; see <see cref="EffectiveTitle"/>.
        /// </summary>
        public string Title;

        /// <summary>
        /// <see cref="Title"/> when set, otherwise the first user message truncated to 100 characters.
        /// </summary>
        public string EffectiveTitle
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Title)) return Title;
                var first = Messages.OfType<UserChatMessage>().FirstOrDefault();
                var text = first != null && first.Content.Count > 0 ? first.Content[0].Text : null;
                if (string.IsNullOrWhiteSpace(text)) return null;
                text = text.Trim().Replace("\r", " ").Replace("\n", " ");
                return text.Length > 100 ? text.Substring(0, 100) : text;
            }
        }

        // ----------------------------------------------------------------
        //  Construction
        // ----------------------------------------------------------------

        /// <summary>
        /// Creates an <see cref="AIAgent"/> from a named
        /// <see cref="AIAgentConfiguration"/>.
        /// Injects the configuration's <see cref="AIAgentConfiguration.EffectiveSystemPrompt"/>
        /// as the first message in the conversation when it is not empty.
        /// </summary>
        /// <param name="agentName">
        /// Name of the <see cref="AIAgentConfiguration"/> to look up.
        /// Pass <c>null</c> or empty to use the default configuration
        /// (set via <see cref="AIServerConfiguration.DefaultAgentGUID"/>).
        /// </param>
        public AIAgent(string agentName = null)
        {
            // Resolve configuration
            if (string.IsNullOrEmpty(agentName))
            {
                var defaultGuid = Repository.Instance.AIConfiguration.DefaultAgentGUID;
                var agents = Repository.Instance.AIConfiguration.AIAgents;
                Configuration = (string.IsNullOrEmpty(defaultGuid)
                        ? agents.Find(a => a.IsEnabled)
                        : agents.Find(a => a.GUID == defaultGuid && a.IsEnabled))
                    ?? throw new System.Exception(
                        "No default AI agent configuration found. " +
                        "Set Default Agent in AI Configuration.");
            }
            else
            {
                Configuration = Repository.Instance.AIConfiguration.AIAgents
                    .Find(a => a.Name == agentName && a.IsEnabled)
                    ?? throw new System.Exception(
                        $"AI agent configuration '{agentName}' not found or is disabled.");
            }

            _provider = Configuration.GetProvider()
                ?? throw new System.Exception(
                    $"AI agent '{Configuration.Name}' has no valid provider configuration.");

            // Seed conversation with the system prompt if one is defined
            seedSystemPrompt();
        }

        /// <summary>
        /// Creates an <see cref="AIAgent"/> directly from an existing
        /// <see cref="AIAgentConfiguration"/> instance.
        /// </summary>
        public AIAgent(AIAgentConfiguration configuration)
        {
            Configuration = configuration
                ?? throw new System.ArgumentNullException(nameof(configuration));

            _provider = Configuration.GetProvider()
                ?? throw new System.Exception(
                    $"AI agent '{Configuration.Name}' has no valid provider configuration.");

            seedSystemPrompt();
        }

        /// <summary>
        /// Creates an <see cref="AIAgent"/> from a configuration with its own provider instead of the provider of the configuration (e.g. a test provider). The costs are still the ones of the provider configuration of the agent.
        /// </summary>
        public AIAgent(AIAgentConfiguration configuration, IAIProvider provider)
        {
            Configuration = configuration
                ?? throw new System.ArgumentNullException(nameof(configuration));
            _provider = provider ?? throw new System.ArgumentNullException(nameof(provider));
            seedSystemPrompt();
        }

        AIAgent(AIAgentConfiguration configuration, SecurityUser securityContext, string culture)
        {
            Configuration = configuration
                ?? throw new System.ArgumentNullException(nameof(configuration));
            SecurityContext = securityContext;
            Culture = culture;
            seedSystemPrompt();
        }

        /// <summary>
        /// Creates an agent without AI provider for a security context: it renders the system prompt (<see cref="SystemPrompt"/>) and the sample prompts of the configuration,
        /// but it cannot chat (e.g. the MCP server, where the AI model is the one of the external client).
        /// </summary>
        public static AIAgent CreateWithoutProvider(AIAgentConfiguration configuration, SecurityUser securityContext, string culture = null)
        {
            return new AIAgent(configuration, securityContext, culture);
        }

        /// <summary>
        /// The system prompt of the agent for its <see cref="SecurityContext"/>: the prompt of the configuration followed by the text rendered by its system prompt script.
        /// </summary>
        public string SystemPrompt => effectiveSystemPrompt;

        /// <summary>
        /// Instruction appended to the system prompt of an agent having skills: when to call load_skill (the description of the tool lists the skills only)
        /// </summary>
        public const string SkillsInstruction =
            "## Skills\r\n" +
            "The tool load_skill returns the detailed instructions of the skills listed in its description, and makes their tools available: " +
            "as soon as a request matches a skill, load it once, before the related work.";

        /// <summary>
        /// Instruction appended to the system prompt when <see cref="ChatSuggestions"/> is set:
        /// the web chat panel renders <c>[[...]]</c> as links that send the suggestion as the next user message.
        /// </summary>
        public const string ChatSuggestionsInstruction =
            "## Clickable suggestions\r\n" +
            "The chat interface renders `[[text]]` as a clickable link that puts `text` in the user's input box, where the user can edit it before sending it as the next message. " +
            "When you end your reply by offering follow-up options or asking the user to choose between alternatives, " +
            "write each option as `[[short label]]`, or `[[short label|full message to send]]` when the label alone would be ambiguous out of context. " +
            "Write the label as the user would phrase the request, in the user's language. " +
            "Each suggestion must stand on its own: when it refers to the current search or list, the full message restates its criteria in business terms " +
            "(e.g. activity, area, size, period), never just \"this search\", \"this list\" or \"this report\". " +
            "Never translate, reword or drop the double brackets. Do not use them for anything else (not for report names, values or links).";

        bool _chatSuggestions = false;
        /// <summary>
        /// When true, <see cref="ChatSuggestionsInstruction"/> is appended to the system prompt
        /// (set by the interactive web chat panel only, so headless callers never get <c>[[...]]</c> tags).
        /// </summary>
        public bool ChatSuggestions
        {
            get { return _chatSuggestions; }
            set
            {
                if (_chatSuggestions == value) return;
                _chatSuggestions = value;
                if (!_customSystemPrompt) setSystemMessage(effectiveSystemPrompt);
            }
        }

        // True once a caller has injected its own prompt with OverrideSystemPrompt: the configuration
        // prompt is then no longer re-applied before each chat turn.
        bool _customSystemPrompt = false;

        string effectiveSystemPrompt
        {
            get
            {
                var prompt = Configuration.EffectiveSystemPrompt;
                var context = systemPromptScriptResult();
                if (!string.IsNullOrWhiteSpace(context))
                    prompt = string.IsNullOrWhiteSpace(prompt) ? context.Trim() : prompt.TrimEnd() + "\r\n\r\n" + context.Trim();
                //The rule to load the skills is here, not in the description of load_skill: a tool description describes the tool only
                if (Configuration.GetSkillConfigurations().Count > 0)
                    prompt = string.IsNullOrWhiteSpace(prompt) ? SkillsInstruction : prompt.TrimEnd() + "\r\n\r\n" + SkillsInstruction;
                if (!_chatSuggestions) return prompt;
                return string.IsNullOrWhiteSpace(prompt) ? ChatSuggestionsInstruction : prompt.TrimEnd() + "\r\n\r\n" + ChatSuggestionsInstruction;
            }
        }

        /// <summary>
        /// Text rendered by the <see cref="AIAgentConfiguration.SystemPromptScriptFile"/> of the configuration (Model = this agent),
        /// appended to the system prompt. A failing script is logged and adds nothing: the chat goes on with the static prompt.
        /// </summary>
        string systemPromptScriptResult()
        {
            var file = Configuration.SystemPromptScriptFile;
            if (string.IsNullOrWhiteSpace(file)) return null;
            try
            {
                var path = Path.IsPathRooted(file) ? file : Path.Combine(Repository.Instance.AIScriptsFolder, file);
                if (!File.Exists(path)) throw new System.Exception($"System Prompt Script File '{path}' not found.");
                //the file date is part of the key: a modified script is compiled again
                var lastWrite = File.GetLastWriteTime(path);
                return RazorHelper.CompileExecute(File.ReadAllText(path), this, "AIAgentPromptScript_" + Configuration.GUID + "_" + lastWrite.Ticks, lastWrite);
            }
            catch (System.Exception ex)
            {
                Helper.WriteLogException($"System Prompt Script of the AI agent '{Configuration.Name}'", ex);
                return null;
            }
        }

        /// <summary>
        /// Returns the sample prompts of the agent for its <see cref="SecurityContext"/>: the lines rendered by the
        /// <see cref="AIAgentConfiguration.SamplePromptsScriptFile"/> of the configuration (Model = this agent), or the prompts of the
        /// <see cref="AIAgentConfiguration.SamplePromptsFile"/> when the script is not set, fails (the error is logged) or renders nothing.
        /// </summary>
        public List<string> GetSamplePrompts()
        {
            var file = Configuration.SamplePromptsScriptFile;
            if (!string.IsNullOrWhiteSpace(file))
            {
                try
                {
                    var path = Path.IsPathRooted(file) ? file : Path.Combine(Repository.Instance.AIScriptsFolder, file);
                    if (!File.Exists(path)) throw new System.Exception($"Sample Prompts Script File '{path}' not found.");
                    //the file date is part of the key: a modified script is compiled again
                    var lastWrite = File.GetLastWriteTime(path);
                    var result = RazorHelper.CompileExecute(File.ReadAllText(path), this, "AIAgentSamplePromptsScript_" + Configuration.GUID + "_" + lastWrite.Ticks, lastWrite);
                    var prompts = AIAgentConfiguration.ParseSamplePrompts((result ?? "").Split('\n'));
                    if (prompts.Count > 0) return prompts;
                }
                catch (System.Exception ex)
                {
                    Helper.WriteLogException($"Sample Prompts Script of the AI agent '{Configuration.Name}'", ex);
                }
            }
            return Configuration.GetSamplePrompts();
        }

        void seedSystemPrompt()
        {
            var prompt = effectiveSystemPrompt;
            if (!string.IsNullOrWhiteSpace(prompt)) Messages.Add(new SystemChatMessage(prompt));
        }

        // ----------------------------------------------------------------
        //  Chat
        // ----------------------------------------------------------------

        /// <summary>
        /// Hard ceiling (in characters) for a single tool result appended to the conversation, see <see cref="AIToolHost.MaxToolResultLength"/>.
        /// </summary>
        public const int MaxToolResultLength = AIToolHost.MaxToolResultLength;

        /// <summary>
        /// Appends a user message to the conversation history, calls the AI using
        /// the tools scoped to this agent (via <see cref="AIAgentConfiguration.GetToolConfigurations"/>)
        /// plus a built-in <c>load_skill</c> tool when the agent has skills
        /// (via <see cref="AIAgentConfiguration.GetSkillConfigurations"/>),
        /// executes any tool calls the AI requests, and repeats until a plain reply is
        /// produced, <paramref name="maxIterations"/> is reached (if positive) or the agent has made
        /// <see cref="AIAgentConfiguration.MaxToolCalls"/> tool calls in the turn.
        /// Falls back to a plain <see cref="IAIProvider.HandleChat"/> call when no tools and no skills are configured.
        /// </summary>
        /// <remarks>
        /// Skills use progressive disclosure: only each skill's name and description are exposed up front
        /// (in the <c>load_skill</c> tool's catalog). When the AI calls <c>load_skill</c>, the skill's full
        /// instructions are returned as the tool result and the skill's own tools are merged into the active
        /// tool set for the rest of the conversation.
        /// </remarks>
        public string Chat(string userMessage, ICancelOperation cancelOperation = null, ReportExecutionLog log = null, ReportExecutionLog toolsLog = null, int maxIterations = 0, Action<string> progress = null)
        {
            //The images of the previous tool results (e.g. pictures of rendered reports) are not sent again: they are replaced by their text
            removeToolResultImages();

            // Chat with the current system prompt of the configuration: a conversation reloaded from a
            // saved chat (or rewound, or kept in a long-lived web session) otherwise keeps the prompt it
            // was started with, and prompt file changes are silently ignored.
            if (!_customSystemPrompt) setSystemMessage(effectiveSystemPrompt);

            LastChatUsage = new AIUsage();
            LastChatCostLimitReached = false;
            LastChatContentFiltered = false;
            //Limits of the user set by the Security Provider: the message is not added to the conversation if refused
            var providerConfiguration = Configuration.GetProviderConfiguration();
            double? costLimit = null;
            LastChatRefusal = SecurityContext?.GetAIChatRefusal();
            if (LastChatRefusal == null && SecurityContext != null)
            {
                costLimit = SecurityContext.GetAIRemainingCost();
                if (costLimit != null && providerConfiguration?.GetCost(new AIUsage()) == null) LastChatRefusal = NoCostConfiguredRefusal;
                else if (costLimit != null && costLimit <= 0) LastChatRefusal = CostLimitReply;
            }
            if (LastChatRefusal != null) return LastChatRefusal;

            var messageCountBefore = Messages.Count;
            try
            {
                return chat(userMessage, providerConfiguration, costLimit, cancelOperation, log, toolsLog, maxIterations, progress);
            }
            catch (AIContentFilterException ex)
            {
                //Request or reply blocked by the content filter of the AI service: the turn is removed from the conversation
                //(sent again, the blocked message would block every next request) and the user gets a clean refusal
                if (log != null) log.LogMessage($"****** Content filter: {ex.Message}");
                Helper.WriteLogEntry("Seal AI", System.Diagnostics.EventLogEntryType.Warning, $"AI agent '{Configuration.Name}', user '{SecurityContext?.WebUserName}': {ex.Message}");
                if (Messages.Count > messageCountBefore) Messages.RemoveRange(messageCountBefore, Messages.Count - messageCountBefore);
                LastChatContentFiltered = true;
                return ContentFilterReply;
            }
            finally
            {
                SecurityContext?.NotifyAIUsage(LastChatUsage, providerConfiguration?.GetCost(LastChatUsage));
            }
        }

        string chat(string userMessage, AIProviderConfiguration providerConfiguration, double? costLimit, ICancelOperation cancelOperation, ReportExecutionLog log, ReportExecutionLog toolsLog, int maxIterations, Action<string> progress)
        {
            var messageCountBefore = Messages.Count;
            void addUsage()
            {
                LastChatUsage.Add(provider.LastUsage);
                TotalUsage.Add(provider.LastUsage);
            }
            bool costLimitReached() => costLimit != null && providerConfiguration.GetCost(LastChatUsage) >= costLimit;
            Messages.Add(new UserChatMessage(userMessage));

            var host = new AIToolHost(Configuration)
            {
                SecurityContext = SecurityContext,
                Culture = Culture,
                AcceptsImages = provider is AIProvider aiProvider && aiProvider.SupportsToolResultImages,
                ExecutionLog = toolsLog
            };

            if (log != null)
            {
                var pc = Configuration.GetProviderConfiguration();
                var systemPrompt = Messages.OfType<SystemChatMessage>().FirstOrDefault()?.Content[0].Text;
                log.LogMessage($"[AIAgent] User: {SecurityContext?.WebUserName}, Provider: {pc?.Name}, Model: {pc?.Model}, ToolGUIDs: {Configuration.ToolGUIDs?.Count ?? 0}, Skills: {host.Skills.Count}, SystemPrompt length: {systemPrompt?.Length ?? 0}");
                log.LogMessage($"****** User Message:\r\n{userMessage}");
            }

            // No tools and no skills — plain chat, no tool loop.
            if (!host.HasTools)
            {
                var plainReply = provider.HandleChat(Messages);
                addUsage();
                return plainReply;
            }

            // Pre-activate the tools of any skill already loaded earlier in this
            // conversation (e.g. a reloaded session) so unlocked tools survive across turns.
            foreach (var s in host.Skills)
            {
                if (IsSkillAlreadyLoaded(s.Name)) host.ActivateSkill(s.Name);
            }

            var tools = host.GetTools();
            //Ceiling of the tool calls of the turn: each round-trip makes at least one call
            var maxToolCalls = Configuration.MaxToolCalls > 0 ? Configuration.MaxToolCalls : AIAgentConfiguration.DefaultMaxToolCalls;
            if (maxIterations <= 0) maxIterations = maxToolCalls;
            var toolCallCount = 0;
            //Guard against the loops: a call identical to an executed call of the turn (same tool, same arguments) is refused when no call
            //executed since was new in the turn: the previous call again, or a cycle of the same calls (e.g. create a report, read it,
            //create it again with the same arguments). The second refusal of the turn ends the tool loop
            var executedCalls = new List<(string Key, bool New)>();
            var repeatedCalls = 0;

            for (int i = 0; i < maxIterations && toolCallCount < maxToolCalls && repeatedCalls < MaxRepeatedToolCalls; i++)
            {
                if (cancelOperation?.Cancel == true) break;

                var reply = provider.HandleChatWithTools(Messages, tools, out var toolCalls);
                addUsage();
                if (toolCalls != null)
                {
                    LastChatUsage.ToolCalls += toolCalls.Count;
                    TotalUsage.ToolCalls += toolCalls.Count;
                }
                if (log != null) log.LogMessage($"****** Chat Reply {i}:\r\n{reply}");

                // AI returned a text response — loop is complete
                if (toolCalls == null || toolCalls.Count == 0)
                    return reply;

                // AI budget of the user reached: the calls are not executed and the turn ends without calling the AI again
                if (costLimitReached())
                {
                    foreach (var toolCall in toolCalls)
                        Messages.Add(new ToolChatMessage(toolCall.Id, "Error: the AI budget of the user is reached, this call was not executed."));
                    return stopByCostLimit();
                }

                bool toolsChanged = false;

                // Execute every requested tool and append the results to the conversation
                foreach (var toolCall in toolCalls)
                {
                    if (cancelOperation?.Cancel == true) break;

                    // Ceiling reached: every call of the reply still needs a result
                    if (++toolCallCount > maxToolCalls)
                    {
                        Messages.Add(new ToolChatMessage(toolCall.Id, $"Error: the limit of {maxToolCalls} tool calls for this request is reached, this call was not executed. Answer the user with what you have done and found so far, and say what remains to be done."));
                        continue;
                    }

                    var callKey = toolCall.Name + "\n" + NormalizeToolArguments(toolCall.Arguments);
                    if (IsRepeatedToolCall(executedCalls, callKey))
                    {
                        repeatedCalls++;
                        if (log != null) log.LogMessage($"****** Repeated Tool Call {i} {toolCall.Name} ({repeatedCalls}/{MaxRepeatedToolCalls}): not executed");
                        Messages.Add(new ToolChatMessage(toolCall.Id, RepeatedToolCallError));
                        continue;
                    }
                    executedCalls.Add((callKey, !executedCalls.Any(c => c.Key == callKey)));

                    progress?.Invoke(host.GetProgressLabel(toolCall));
                    var result = host.Execute(toolCall, cancelOperation);
                    if (result.ToolsChanged) toolsChanged = true;

                    if (result.IsSkillLoad)
                    {
                        if (log != null) log.LogMessage($"****** Skill Load {i}\r\nArguments:\r\n{toolCall.Arguments}\r\nReply:\r\n{result.Text}");
                        Messages.Add(new ToolChatMessage(toolCall.Id, result.Text));
                        continue;
                    }

                    if (log != null && result.Error != null) log.LogMessage($"****** Tool Call Error {i} {toolCall.Name}\r\nArguments:\r\n{toolCall.Arguments}\r\n{result.Error}");
                    if (log != null) log.LogMessage($"****** Tool Call {i} {toolCall.Name}\r\nArguments:\r\n{toolCall.Arguments}\r\nReply:\r\n{result.Text}" + (toolCall.ResultImages.Count > 0 ? $"\r\n({toolCall.ResultImages.Count} image(s))" : ""));
                    if (result.Images.Count > 0)
                    {
                        // Text first: the saved conversation keeps the text of the first part
                        var parts = new List<ChatMessageContentPart>() { ChatMessageContentPart.CreateTextPart(string.IsNullOrEmpty(result.Text) ? " " : result.Text) };
                        foreach (var image in result.Images)
                            parts.Add(ChatMessageContentPart.CreateImagePart(BinaryData.FromBytes(image.Data), image.MediaType));
                        Messages.Add(new ToolChatMessage(toolCall.Id, parts));
                    }
                    else Messages.Add(new ToolChatMessage(toolCall.Id, result.Text));
                }
                if (cancelOperation?.Cancel == true) break;

                // A skill unlocked new tools — rebuild the tool list for the next iteration.
                if (toolsChanged) tools = host.GetTools();
                // Continue: send again with the tool results now in the history
            }

            // Safety net: max iterations, tool calls or repeated calls reached — ask for a plain reply without tools
            if (cancelOperation?.Cancel == true)
            {
                Messages.RemoveRange(messageCountBefore, Messages.Count - messageCountBefore);
                return "";
            }
            if (costLimitReached()) return stopByCostLimit();
            var finalReply = provider.HandleChat(Messages);
            addUsage();
            return finalReply;
        }

        /// <summary>
        /// True when a tool call identical to <paramref name="callKey"/> was executed in the turn and no call executed since it was new in the
        /// turn (each one repeats a call made before): the call would give the same result again, in a loop (the previous call again, or a cycle
        /// such as create a report, read it, create it again). A call executed after a new call (e.g. execute, patch, execute again) is not repeated.
        /// </summary>
        public static bool IsRepeatedToolCall(List<(string Key, bool New)> executedCalls, string callKey)
        {
            var last = executedCalls.FindLastIndex(c => c.Key == callKey);
            if (last < 0) return false;
            for (int j = last + 1; j < executedCalls.Count; j++)
            {
                if (executedCalls[j].New) return false;
            }
            return true;
        }

        /// <summary>
        /// Number of refused repeated tool calls (identical to an earlier call, nothing new since) ending the tool loop of a turn: the agent is then asked for a final reply without tools.
        /// </summary>
        public const int MaxRepeatedToolCalls = 2;

        /// <summary>
        /// Result sent to the model for a tool call identical to an earlier call of the turn with nothing new done since, which is not executed.
        /// </summary>
        public const string RepeatedToolCallError = "Error: this call is identical to an earlier call of this request (same tool, same arguments) and the calls made since only repeated earlier calls: its result is above and would not change. Do not repeat it: change your approach or the arguments (e.g. patch the report instead of creating it again, add a restriction) or answer the user with what you have done and found.";

        /// <summary>
        /// Normalized text of the JSON arguments of a tool call (no formatting, properties sorted by name) to compare two calls; the text itself if it is not JSON.
        /// </summary>
        public static string NormalizeToolArguments(string arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments)) return "";
            try
            {
                return normalizeJson(System.Text.Json.Nodes.JsonNode.Parse(arguments))?.ToJsonString() ?? "";
            }
            catch
            {
                return arguments.Trim();
            }
        }

        static System.Text.Json.Nodes.JsonNode normalizeJson(System.Text.Json.Nodes.JsonNode node)
        {
            if (node is System.Text.Json.Nodes.JsonObject obj)
            {
                var sorted = new System.Text.Json.Nodes.JsonObject();
                foreach (var property in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
                    sorted[property.Key] = normalizeJson(property.Value);
                return sorted;
            }
            if (node is System.Text.Json.Nodes.JsonArray array)
                return new System.Text.Json.Nodes.JsonArray(array.Select(normalizeJson).ToArray());
            return node?.DeepClone();
        }

        string stopByCostLimit()
        {
            LastChatCostLimitReached = true;
            Messages.Add(new AssistantChatMessage(CostLimitReply));
            return CostLimitReply;
        }

        /// <summary>
        /// Replaces the tool results having images by their text only, so that the images are sent to the model once.
        /// </summary>
        void removeToolResultImages()
        {
            for (int i = 0; i < Messages.Count; i++)
            {
                if (Messages[i] is ToolChatMessage tool && tool.Content.Any(p => p.Kind == ChatMessageContentPartKind.Image))
                {
                    var text = tool.Content.Count > 0 && tool.Content[0].Kind == ChatMessageContentPartKind.Text ? tool.Content[0].Text : "";
                    Messages[i] = new ToolChatMessage(tool.ToolCallId, text + "\r\n[The picture returned with this result is no longer available]");
                }
            }
        }

        /// <summary>
        /// Returns <c>true</c> when a <c>load_skill</c> call for <paramref name="skillName"/> already appears
        /// in the conversation history, so its tools can be pre-activated on a resumed session.
        /// </summary>
        private bool IsSkillAlreadyLoaded(string skillName)
        {
            foreach (var m in Messages)
            {
                // AssistantToolCallsChatMessage (raw-HTTP providers) extends AssistantChatMessage — check first.
                if (m is AssistantToolCallsChatMessage atcm)
                {
                    if (atcm.AIToolCalls.Any(tc => tc.Name == AIToolHost.LoadSkillToolName && AIToolHost.ExtractSkillName(tc.Arguments) == skillName))
                        return true;
                }
                else if (m is AssistantChatMessage asst && asst.ToolCalls != null)
                {
                    if (asst.ToolCalls.Any(tc => tc.FunctionName == AIToolHost.LoadSkillToolName && AIToolHost.ExtractSkillName(tc.FunctionArguments?.ToString()) == skillName))
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Same as <see cref="Chat"/> but returns the reply sanitized as safe HTML.
        /// </summary>
        public string ChatHtml(string userMessage, ICancelOperation cancelOperation = null, ReportExecutionLog log = null, ReportExecutionLog toolsLog = null, int maxIterations = 0)
        {
            var raw = Chat(userMessage, cancelOperation, log, toolsLog, maxIterations);
            var sanitizer = new HtmlSanitizer();
            sanitizer.AllowedAttributes.Add("class");
            return sanitizer.Sanitize(raw);
        }

        /// <summary>
        /// Sends a plain user message to the AI without any tools and returns
        /// the reply. Useful when you want a simple single-turn exchange that
        /// bypasses the agentic tool loop.
        /// </summary>
        public string ChatSimple(string userMessage)
        {
            Messages.Add(new UserChatMessage(userMessage));
            LastChatUsage = new AIUsage();
            var reply = provider.HandleChat(Messages);
            LastChatUsage.Add(provider.LastUsage);
            TotalUsage.Add(provider.LastUsage);
            SecurityContext?.NotifyAIUsage(LastChatUsage, Configuration.GetProviderConfiguration()?.GetCost(LastChatUsage));
            return reply;
        }

        /// <summary>
        /// Asks the AI to summarise the current conversation as a short, friendly
        /// title (a few words). Uses the same provider/model as the conversation,
        /// without tools, and works on a copy of <see cref="Messages"/> so the
        /// persisted history is never modified. Returns <c>null</c> when no
        /// conversation exists yet or on any failure, so callers can fall back to
        /// their default naming.
        /// </summary>
        public string GenerateTitle()
        {
            try
            {
                // Need at least one real exchange to summarise.
                if (!Messages.OfType<UserChatMessage>().Any()) return null;
                // No AI call when the limits of the user refuse it
                if (SecurityContext != null && (SecurityContext.GetAIChatRefusal() != null || SecurityContext.GetAIRemainingCost() <= 0)) return null;

                var temp = new List<ChatMessage>(Messages)
                {
                    new UserChatMessage(
                        "Summarize this conversation as a short title of 3 to 6 words. " +
                        "Reply with the title only: plain text, no quotes, no trailing punctuation.")
                };

                var title = provider.HandleChat(temp);
                TotalUsage.Add(provider.LastUsage);
                SecurityContext?.NotifyAIUsage(provider.LastUsage, Configuration.GetProviderConfiguration()?.GetCost(provider.LastUsage));
                if (string.IsNullOrWhiteSpace(title)) return null;

                // Keep the first line only and strip surrounding quotes.
                title = title.Split('\n')[0].Trim().Trim('"', '\'', '`').Trim();
                if (title.Length > 60) title = title.Substring(0, 60).Trim();

                return string.IsNullOrWhiteSpace(title) ? null : title;
            }
            catch
            {
                return null;
            }
        }

        // ----------------------------------------------------------------
        //  Conversation management
        // ----------------------------------------------------------------

        /// <summary>
        /// Replaces the leading system message in <see cref="Messages"/> with
        /// <paramref name="prompt"/>.  If <paramref name="prompt"/> is null or
        /// whitespace the existing system message (if any) is simply removed.
        /// Call this before <see cref="Chat"/> to inject a parameter-driven system
        /// prompt that overrides the one from <see cref="AIAgentConfiguration.EffectiveSystemPrompt"/>
        /// (kept until <see cref="Clear"/>: the configuration prompt is no longer re-applied at each turn).
        /// </summary>
        public void OverrideSystemPrompt(string prompt)
        {
            _customSystemPrompt = true;
            setSystemMessage(prompt);
        }

        void setSystemMessage(string prompt)
        {
            lock (Messages)
            {
                //every leading system message is replaced: a conversation saved with several copies of the prompt
                //(concurrent clears of a web session) gets only one again
                while (Messages.Count > 0 && Messages[0] is SystemChatMessage)
                    Messages.RemoveAt(0);

                if (!string.IsNullOrWhiteSpace(prompt))
                    Messages.Insert(0, new SystemChatMessage(prompt));
            }
        }

        /// <summary>
        /// Rewinds the conversation to just before the user turn at
        /// <paramref name="userMessageIndex"/> (0-based, counting only user messages).
        /// Removes that user message and every message that followed it — including the
        /// assistant replies, tool calls and tool results — so the conversation returns to
        /// the state it had before that message was sent.
        /// Returns the text of the removed user message (so the caller can re-populate the
        /// input box), or <c>null</c> when the index is out of range.
        /// </summary>
        public string RewindToUserMessage(int userMessageIndex)
        {
            if (userMessageIndex < 0) return null;

            int count = 0;
            for (int i = 0; i < Messages.Count; i++)
            {
                if (Messages[i] is UserChatMessage usr)
                {
                    if (count == userMessageIndex)
                    {
                        var text = usr.Content.Count > 0 ? usr.Content[0].Text : string.Empty;
                        Messages.RemoveRange(i, Messages.Count - i);
                        return text;
                    }
                    count++;
                }
            }
            return null;
        }

        /// <summary>
        /// Resets the conversation history, re-seeding it with the system
        /// prompt when one is configured.
        /// </summary>
        public void Clear()
        {
            //the prompt is rendered first (it can take seconds: user context of the agent), then the conversation is reset in one step:
            //concurrent clears of the same web session (button clicked several times) gave several copies of the system prompt
            var prompt = effectiveSystemPrompt;
            lock (Messages)
            {
                Messages.Clear();
                if (!string.IsNullOrWhiteSpace(prompt)) Messages.Add(new SystemChatMessage(prompt));
            }
            Title = null;
            LastChatUsage = new AIUsage();
            TotalUsage = new AIUsage();
            _customSystemPrompt = false;
        }

        /// <summary>
        /// Number of messages currently in the conversation (including the
        /// system prompt when present).
        /// </summary>
        public int MessageCount => Messages.Count;

        /// <summary>
        /// Current security user of the agent
        /// </summary>
        public SecurityUser SecurityContext = null;

        /// <summary>
        /// Two-letter ISO culture code (e.g. "fr") used to translate the progress ("thinking") labels
        /// in the caller's locale. Set it per request from the session culture before calling
        /// <see cref="Chat"/>; leave null to use the repository's current culture.
        /// </summary>
        public string Culture = null;

        // ----------------------------------------------------------------
        //  Serialisation  (JSON format)
        // ----------------------------------------------------------------

        /// <summary>
        /// Serialises the current conversation to a <see cref="ChatSessionFile"/> object.
        /// </summary>
        /// <param name="infos">
        /// Key/value pairs that describe the session (Type, Name, Description, Instance …).
        /// Pass <c>null</c> to produce an empty Infos list.
        /// </param>
        public ChatSessionFile ToSessionFile(List<StringPair> infos = null)
        {
            var session = new ChatSessionFile
            {
                Infos = infos ?? new List<StringPair>()
            };

            foreach (var msg in Messages)
            {
                // AssistantToolCallsChatMessage extends AssistantChatMessage and must be
                // handled first (before the base type) via an explicit is-check.
                if (msg is AssistantToolCallsChatMessage atcm)
                {
                    var toolCalls = atcm.AIToolCalls
                        .Select(tc => new ChatSessionToolCall { Id = tc.Id, FunctionName = tc.Name, Arguments = tc.Arguments })
                        .ToList();
                    session.Messages.Add(new ChatSessionMessage
                    {
                        Type      = "AssistantChatMessage",
                        Content   = atcm.TextContent ?? string.Empty,
                        ToolCalls = toolCalls
                    });
                    continue;
                }

                string type;
                string content;
                string toolCallId = null;
                List<ChatSessionToolCall> sessionToolCalls = null;

                switch (msg)
                {
                    case SystemChatMessage sys:
                        type    = "SystemChatMessage";
                        content = sys.Content.Count > 0 ? sys.Content[0].Text : string.Empty;
                        break;
                    case UserChatMessage usr:
                        type    = "UserChatMessage";
                        content = usr.Content.Count > 0 ? usr.Content[0].Text : string.Empty;
                        break;
                    case AssistantChatMessage asst:
                        type    = "AssistantChatMessage";
                        content = asst.Content.Count > 0 ? asst.Content[0].Text : string.Empty;
                        // Azure SDK-native path: ToolCalls is populated on the base class
                        if (asst.ToolCalls != null && asst.ToolCalls.Count > 0)
                        {
                            sessionToolCalls = asst.ToolCalls
                                .Select(tc => new ChatSessionToolCall
                                {
                                    Id           = tc.Id,
                                    FunctionName = tc.FunctionName,
                                    Arguments    = tc.FunctionArguments.ToString()
                                })
                                .ToList();
                        }
                        break;
                    case ToolChatMessage tool:
                        type       = "ToolChatMessage";
                        content    = tool.Content.Count > 0 ? tool.Content[0].Text : string.Empty;
                        toolCallId = tool.ToolCallId;
                        break;
                    default:
                        continue; // skip unknown message types
                }

                // Save the entry when it has text, tool calls, or is a tool result.
                // Tool-call agent messages may have empty text but must still be saved
                // so that the paired ToolChatMessage entries are not orphaned on reload.
                bool hasToolCalls = sessionToolCalls != null && sessionToolCalls.Count > 0;
                if (!string.IsNullOrEmpty(content) || hasToolCalls || type == "ToolChatMessage")
                {
                    session.Messages.Add(new ChatSessionMessage
                    {
                        Type       = type,
                        Content    = content,
                        ToolCallId = toolCallId,
                        ToolCalls  = sessionToolCalls
                    });
                }
            }

            return session;
        }

        /// <summary>
        /// Saves the current conversation to a JSON file.
        /// </summary>
        /// <param name="path">Full file-system path (including file name and extension).</param>
        /// <param name="infos">Session metadata to embed in the file.</param>
        public void SaveToFile(string path, List<StringPair> infos = null)
        {
            var dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var session = ToSessionFile(infos);
            var json = JsonConvert.SerializeObject(session, Newtonsoft.Json.Formatting.Indented);
            File.WriteAllText(path, json, System.Text.Encoding.UTF8);
        }

        /// <summary>
        /// Restores the conversation history from a <see cref="ChatSessionFile"/>.
        /// The current <see cref="Messages"/> list is cleared first.
        /// </summary>
        public void LoadFromSessionFile(ChatSessionFile session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));

            Messages.Clear();
            foreach (var entry in session.Messages)
            {
                ChatMessage msg;
                switch (entry.Type)
                {
                    case "SystemChatMessage":
                        msg = new SystemChatMessage(entry.Content ?? string.Empty);
                        break;
                    case "UserChatMessage":
                        msg = new UserChatMessage(entry.Content ?? string.Empty);
                        break;
                    case "AssistantChatMessage":
                        if (entry.ToolCalls != null && entry.ToolCalls.Count > 0)
                        {
                            // Reconstruct using SDK-native ChatToolCall objects so that both
                            // the Azure SDK provider (CompleteChat) and the OpenAI custom-HTTP
                            // provider (SerializeMessage) can serialise tool_calls correctly.
                            var sdkToolCalls = entry.ToolCalls
                                .Select(tc => ChatToolCall.CreateFunctionToolCall(
                                    tc.Id, tc.FunctionName, BinaryData.FromString(tc.Arguments ?? "{}")))
                                .ToList();
                            msg = new AssistantChatMessage(sdkToolCalls);
                        }
                        else
                        {
                            msg = new AssistantChatMessage(entry.Content ?? string.Empty);
                        }
                        break;
                    case "ToolChatMessage":
                        // Only valid when paired with a preceding AssistantToolCallsChatMessage.
                        msg = !string.IsNullOrEmpty(entry.ToolCallId)
                            ? new ToolChatMessage(entry.ToolCallId, entry.Content ?? string.Empty)
                            : null;
                        break;
                    default:
                        msg = null;
                        break;
                }
                if (msg != null) Messages.Add(msg);
            }
        }

        /// <summary>
        /// Loads a conversation from a JSON file and returns both the agent
        /// and the embedded session metadata.
        /// The agent is built from the configuration whose Name matches the
        /// <c>Name</c> info key; falls back to the default configuration when not found.
        /// </summary>
        /// <param name="path">Full file-system path to the file.</param>
        /// <returns>A tuple of the restored agent and the raw session file.</returns>
        public static (AIAgent agent, ChatSessionFile session) LoadFromFile(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Chat session file not found.", path);

            var json = File.ReadAllText(path, System.Text.Encoding.UTF8);
            var session = JsonConvert.DeserializeObject<ChatSessionFile>(json)
                          ?? throw new InvalidOperationException("Invalid json file: could not deserialise.");

            // Resolve agent configuration by name (fall back to default)
            var agentName = session.GetInfo("Name");
            AIAgent agent;
            try { agent = new AIAgent(agentName); }
            catch { agent = new AIAgent(); }

            // Replace the seeded system prompt with the saved history
            agent.LoadFromSessionFile(session);
            return (agent, session);
        }
    }
}
