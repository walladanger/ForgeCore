using System;
using System.IO;
using Lcc.Contracts;

namespace Lcc.Agent.Codex;

public class CodexAgentAdapter : IAgentAdapter
{
    public string AgentName => "Codex";

    public bool IsInstalled()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var codexFolder = Path.Combine(home, ".codex");
        if (Directory.Exists(codexFolder))
        {
            return true;
        }

        var path = Environment.GetEnvironmentVariable("PATH");
        if (path != null && (path.Contains("codex", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }
}
