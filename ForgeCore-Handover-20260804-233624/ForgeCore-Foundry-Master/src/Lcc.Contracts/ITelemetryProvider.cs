using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Lcc.Contracts;

public interface ITelemetryProvider
{
    string Name { get; }
    Task<IEnumerable<MetricSample>> CollectSamplesAsync(CancellationToken cancellationToken);
}
