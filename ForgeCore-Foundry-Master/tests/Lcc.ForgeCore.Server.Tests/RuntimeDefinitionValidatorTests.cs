using ForgeCore.Server.Models;

namespace Lcc.ForgeCore.Server.Tests;

public class RuntimeDefinitionValidatorTests
{
    private static RuntimeDefinition Valid() => new()
    {
        Id = "llama-cpp",
        DisplayName = "llama.cpp server",
        BaseUrl = "http://127.0.0.1:8080/v1",
        HealthPath = "/models"
    };

    [Fact]
    public void AcceptsWellFormedDefinition()
    {
        Assert.True(RuntimeDefinitionValidator.IsValid("llama-cpp", Valid()));
    }

    [Fact]
    public void RejectsMismatchedRouteId()
    {
        Assert.False(RuntimeDefinitionValidator.IsValid("other", Valid()));
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("has space")]
    [InlineData("")]
    public void RejectsUnsafeRuntimeId(string id)
    {
        var runtime = Valid();
        runtime.Id = id;
        Assert.False(RuntimeDefinitionValidator.IsValid(id, runtime));
    }

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://127.0.0.1/models")]
    [InlineData("http://user:pass@127.0.0.1:8080/v1")]
    [InlineData("not-a-url")]
    public void RejectsUnsafeBaseUrl(string baseUrl)
    {
        var runtime = Valid();
        runtime.BaseUrl = baseUrl;
        Assert.False(RuntimeDefinitionValidator.IsValid(runtime.Id, runtime));
    }

    [Theory]
    [InlineData("//evil.example.com/models")]
    [InlineData("http://evil.example.com/models")]
    [InlineData("/../../admin")]
    [InlineData("")]
    public void RejectsUnsafeHealthPath(string healthPath)
    {
        var runtime = Valid();
        runtime.HealthPath = healthPath;
        Assert.False(RuntimeDefinitionValidator.IsValid(runtime.Id, runtime));
    }

    [Fact]
    public void RejectsOversizedArguments()
    {
        var runtime = Valid();
        runtime.Arguments = new string('a', 5000);
        Assert.False(RuntimeDefinitionValidator.IsValid(runtime.Id, runtime));
    }
}
