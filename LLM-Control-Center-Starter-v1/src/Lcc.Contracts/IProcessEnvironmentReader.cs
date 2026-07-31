using System.Collections.Generic;

namespace Lcc.Contracts;

/// <summary>
/// Reads the environment block of a running process. Used to prove an
/// environment-backed setting actually took effect (not just saved).
/// </summary>
public interface IProcessEnvironmentReader
{
    /// <summary>Returns the environment variables of the process with the given id.</summary>
    IReadOnlyDictionary<string, string> ReadEnvironment(int processId);

    /// <summary>True if the reader can inspect processes on this platform.</summary>
    bool IsSupported { get; }
}
