namespace Lcc.Contracts;

public enum SettingVerificationMethod
{
    None,
    ProcessEnvironment,
    RuntimeApiReadback,
    FileContent,
    HealthCheck,
    SmokeInference
}
