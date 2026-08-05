using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Lcc.Contracts;

public interface IBenchmarkDefinitionCatalog
{
    Task<IEnumerable<BenchmarkDefinition>> GetStandardDefinitionsAsync(CancellationToken cancellationToken);
}
