using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenClawAssistant.Agent.Tools;
using OpenClawAssistant.Core.Models;

namespace OpenClawAssistant.Agent
{
    public class AgentBuilder(ILLMprovider _llmProvider, IOptions<AgentConfig> _options, IEnumerable<ITools> _tools)
    {
        public async Task<AIAgent> BuildAgentAsync(CancellationToken cancellationToken = default)
        {
            var config = _options.Value;


            // Build combined instructions from base config + workspace prompt files
            // (maps to OpenClaw's AGENTS.md, SOUL.md, TOOLS.md injection).
            var instructions = WorkspacePromptLoader.BuildInstructions(config.Instructions);

            // Session pruning: limit history size to prevent unbounded context growth.
            // Maps to OpenClaw's session compaction/pruning.
            var chatHistoryProvider = config.MaxHistoryMessages > 0
                ? new InMemoryChatHistoryProvider(new InMemoryChatHistoryProviderOptions
                {
                    ChatReducer = new MessageCountingChatReducer(config.MaxHistoryMessages)
                })
                : new InMemoryChatHistoryProvider();

            // Build tools
            var tools = new List<AITool>();
            foreach (var toolProvider in _tools)
            {
                var providedTools = await toolProvider.GetToolsAsync(cancellationToken);
                tools.AddRange(providedTools);
            }

            AIAgent agent = _llmProvider.GetChatClient()
                .AsAIAgent(new ChatClientAgentOptions
                {
                    Name = "OpenClawAssistant",
                    ChatOptions = new() { Instructions = instructions, Tools = tools },
                    ChatHistoryProvider = chatHistoryProvider
                });

            return agent;

        }
    }
}
