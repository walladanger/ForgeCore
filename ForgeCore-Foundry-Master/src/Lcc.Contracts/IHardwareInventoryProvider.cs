using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Lcc.Contracts;

public interface IHardwareInventoryProvider
{
    Task<IEnumerable<HardwareDevice>> GetDevicesAsync(CancellationToken cancellationToken);
}
