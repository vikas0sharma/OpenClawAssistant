using Microsoft.Extensions.AI;

namespace OpenClawAssistant.Agent
{
    public interface ILLMprovider
    {
        public IChatClient GetChatClient();
    }
}
