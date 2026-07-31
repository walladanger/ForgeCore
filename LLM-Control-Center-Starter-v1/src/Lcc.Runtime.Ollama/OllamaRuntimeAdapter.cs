using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Runtime.Ollama;

public class OllamaRuntimeAdapter : IRuntimeAdapter
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;
    public string RuntimeName => "Ollama";

    public OllamaRuntimeAdapter(HttpClient httpClient, string baseUrl = "http://localhost:11434")
    {
        _httpClient = httpClient;
        _baseUrl = baseUrl.TrimEnd('/');
    }

    public OllamaRuntimeAdapter() : this(new HttpClient { Timeout = TimeSpan.FromSeconds(2) })
    {
    }

    public async Task<bool> CheckOnlineAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = await _httpClient.GetAsync($"{_baseUrl}/api/tags", cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<IEnumerable<string>> GetLoadedModelsAsync(CancellationToken cancellationToken)
    {
        var models = new List<string>();
        try
        {
            var response = await _httpClient.GetStringAsync($"{_baseUrl}/api/ps", cancellationToken);
            var json = JsonSerializer.Deserialize<JsonNode>(response);
            var modelsNode = json?["models"]?.AsArray();
            if (modelsNode != null)
            {
                foreach (var modelNode in modelsNode)
                {
                    var name = modelNode?["name"]?.ToString();
                    if (!string.IsNullOrEmpty(name))
                    {
                        models.Add(name);
                    }
                }
            }
        }
        catch
        {
            // Fail silently if offline or endpoint is empty
        }
        return models;
    }
}
