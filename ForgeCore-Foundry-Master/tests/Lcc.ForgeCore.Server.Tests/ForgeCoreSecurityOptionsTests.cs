using ForgeCore.Server.Security;

namespace Lcc.ForgeCore.Server.Tests;

public class ForgeCoreSecurityOptionsTests
{
    [Fact]
    public void LoopbackListenerDoesNotRequireApiKey()
    {
        var options = ForgeCoreSecurityOptions.Create("http://127.0.0.1:5271", new Dictionary<string, string?>());

        Assert.True(options.LoopbackOnly);
        Assert.Null(options.ApiKey);
        Assert.Equal(ForgeCoreSecurityOptions.DefaultMaxRequestBytes, options.MaxRequestBytes);
    }

    [Theory]
    [InlineData("http://0.0.0.0:5271")]
    [InlineData("http://127.0.0.1:5271;http://192.168.1.10:5271")]
    [InlineData("http://+:5271")]
    public void NetworkListenerWithoutApiKeyIsRejected(string urls)
    {
        Assert.Throws<InvalidOperationException>(() =>
            ForgeCoreSecurityOptions.Create(urls, new Dictionary<string, string?>()));
    }

    [Fact]
    public void NetworkListenerWithApiKeyIsAllowed()
    {
        var options = ForgeCoreSecurityOptions.Create(
            "http://0.0.0.0:5271",
            new Dictionary<string, string?> { ["FORGECORE_API_KEY"] = " secret " });

        Assert.False(options.LoopbackOnly);
        Assert.Equal("secret", options.ApiKey);
    }

    [Fact]
    public void MaxRequestBytesIsConfigurable()
    {
        var options = ForgeCoreSecurityOptions.Create(
            "http://localhost:5271",
            new Dictionary<string, string?> { ["FORGECORE_MAX_REQUEST_BYTES"] = "1024" });

        Assert.Equal(1024, options.MaxRequestBytes);
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("localhost", true)]
    [InlineData("[::1]", true)]
    [InlineData("evil.example.com", false)]
    [InlineData("192.168.1.10", false)]
    public void LoopbackHostsAreRecognised(string host, bool expected)
    {
        Assert.Equal(expected, ForgeCoreSecurityOptions.IsLoopbackHost(host));
    }
}
