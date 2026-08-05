using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Benchmarks;

public class BenchmarkDefinitionCatalog : IBenchmarkDefinitionCatalog
{
    public Task<IEnumerable<BenchmarkDefinition>> GetStandardDefinitionsAsync(CancellationToken cancellationToken)
    {
        var definitions = new List<BenchmarkDefinition>
        {
            new()
            {
                Id = "std-short",
                Name = "Short generation",
                Description = "A short, low-parameter generation. Fast, low energy.",
                Category = "Generation",
                Prompt = "Write one short sentence about the history of computing.",
                MaxTokens = 64,
                Temperature = 0.7,
                Tags = new[] { "fast", "smoke" }
            },
            new()
            {
                Id = "std-medium",
                Name = "Medium generation",
                Description = "A paragraph-length generation. Good balance of speed and energy signal.",
                Category = "Generation",
                Prompt = "Write a paragraph explaining how a modern GPU accelerates neural network inference.",
                MaxTokens = 256,
                Temperature = 0.7,
                Tags = new[] { "balanced" }
            },
            new()
            {
                Id = "std-long",
                Name = "Long generation",
                Description = "A long generation that stresses sustained throughput and thermal behavior.",
                Category = "Generation",
                Prompt = "Write a detailed essay about the trade-offs between local and hosted large language model inference, covering cost, privacy, latency, and energy use.",
                MaxTokens = 1024,
                Temperature = 0.8,
                Tags = new[] { "stress", "thermal" }
            }
        };

        return Task.FromResult<IEnumerable<BenchmarkDefinition>>(definitions);
    }
}
