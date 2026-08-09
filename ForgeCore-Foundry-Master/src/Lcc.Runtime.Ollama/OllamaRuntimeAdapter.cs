using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Lcc.Contracts;

namespace Lcc.Runtime.Ollama;

public class OllamaRuntimeAdapter : IRuntimeAdapter
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;
    private readonly ILogger<OllamaRuntimeAdapter> _logger;
    public string RuntimeName => "Ollama";

    public OllamaRuntimeAdapter(
        HttpClient httpClient,
        string baseUrl = "http://localhost:11434",
        ILogger<OllamaRuntimeAdapter>? logger = null)
    {
        _httpClient = httpClient;
        _baseUrl = baseUrl.TrimEnd('/');
        _logger = logger ?? NullLogger<OllamaRuntimeAdapter>.Instance;
    }

    public OllamaRuntimeAdapter(HttpClient httpClient, ILogger<OllamaRuntimeAdapter> logger)
        : this(httpClient, "http://localhost:11434", logger)
    {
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Ollama health probe failed for {BaseUrl}.", _baseUrl);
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Offline runtimes are expected; the caller only needs an empty list.
            _logger.LogDebug(exception, "Could not read loaded models from {BaseUrl}.", _baseUrl);
        }
        return models;
    }
}
