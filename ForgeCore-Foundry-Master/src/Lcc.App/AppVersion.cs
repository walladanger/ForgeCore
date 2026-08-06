using System;

namespace Lcc.App;

public static class AppVersion
{
    public const string Number = "0.2.4";
    public const string AssemblyNumber = "0.2.4.0";
    public const string DisplayName = "ForgeCore Foundry v0.2.4";
    public const string FilePrefix = "ForgeCoreFoundry-v0.2.4";

    public static string ArtifactName(string stem, string extension)
    {
        var normalizedExtension = extension.StartsWith('.') ? extension : "." + extension;
        return $"{FilePrefix}-{stem}-{DateTime.Now:yyyyMMdd-HHmmss}{normalizedExtension}";
    }
}
