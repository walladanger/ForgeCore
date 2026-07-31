using System.Threading;
using System.Threading.Tasks;

namespace Lcc.Contracts;

public interface IConfigurationTransactionHandler
{
    Task<bool> ApplyChangeSetAsync(ConfigurationChangeSet changeSet, CancellationToken cancellationToken);
}
