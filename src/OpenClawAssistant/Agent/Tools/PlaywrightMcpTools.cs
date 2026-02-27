using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;

namespace OpenClawAssistant.Agent.Tools
{
    public class PlaywrightMcpTools : ITools
    {
        async Task<IEnumerable<AITool>> ITools.GetToolsAsync(CancellationToken token)
        {
            var clientTransport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "Playwright",
                Command = "npx",
                Arguments = ["-y", "@playwright/mcp@latest"],
            });
            var options = new McpClientOptions
            {
                InitializationTimeout = TimeSpan.FromMinutes(5),
            };

            var client = await McpClient.CreateAsync(clientTransport, options, cancellationToken: token);

            // Print the list of tools available from the server.
            var tools = await client.ListToolsAsync(cancellationToken: token);

            return [.. tools.Cast<AITool>()];
        }
    }
}
