using Xunit;
using Lcc.Contracts;
using System;

namespace Lcc.Core.Tests;

public class ConfigurationTests
{
    [Fact]
    public void TestConfigurationStatesExist()
    {
        var expectedStates = new[] {
            "Requested", "Saved", "Effective", "Verified", 
            "Unsupported", "Unknown", "Failed", "RolledBack"
        };

        foreach (ConfigurationChangeState val in Enum.GetValues(typeof(ConfigurationChangeState)))
        {
            Assert.Contains(val.ToString(), expectedStates);
        }
    }
}
