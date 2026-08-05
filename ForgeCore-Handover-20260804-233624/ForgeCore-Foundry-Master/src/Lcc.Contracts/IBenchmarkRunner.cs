using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Lcc.Contracts;

public interface IBenchmarkRunner
{
    string RuntimeName { get; }
    Task<BenchmarkRunResult> RunAsync(
        BenchmarkDefinition definition,
        string model,
        IReadOnlyDictionary<string, string>? options,
        CancellationToken cancellationToken);
}
