using System;
using System.IO;
using Lcc.Contracts;

namespace Lcc.Agent.OpenCode;

public class OpenCodeAgentAdapter : IAgentAdapter
{
    public string AgentName => "OpenCode";

    public bool IsInstalled()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var configFolder = Path.Combine(home, ".opencode");
        if (Directory.Exists(configFolder))
        {
            return true;
        }

        var path = Environment.GetEnvironmentVariable("PATH");
        return path != null && path.Contains("opencode", StringComparison.OrdinalIgnoreCase);
    }
}
