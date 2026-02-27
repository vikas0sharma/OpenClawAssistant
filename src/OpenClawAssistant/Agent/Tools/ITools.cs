using Microsoft.Extensions.AI;

namespace OpenClawAssistant.Agent.Tools
{
    public interface ITools
    {
        public Task<IEnumerable<AITool>> GetToolsAsync(CancellationToken token);
    }
}
