using Microsoft.Extensions.AI;
using OllamaSharp;

namespace OpenClawAssistant.Agent.Providers
{
    public class Ollama(IHttpClientFactory _factory, IConfiguration _configuration) : ILLMprovider
    {
        IChatClient ILLMprovider.GetChatClient()
        {
            HttpClient client = _factory.CreateClient("Ollama");
            client.BaseAddress = new Uri("https://ollama.com/");
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _configuration["OllamaApiKey"]);

            OllamaApiClient chatClient = new(client, "gpt-oss:20b");

            return chatClient;
        }
    }
}
