using Xunit;
using Lcc.Core.Diagnostics;
using Lcc.Core.Text;

namespace Lcc.Core.Tests;

public class CsvTextTests
{
    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("line\nbreak", "\"line\nbreak\"")]
    public void EscapeQuotesOnlyWhenRequired(string input, string expected)
    {
        Assert.Equal(expected, CsvText.Escape(input));
    }

    [Fact]
    public void QuoteAlwaysWrapsAndDoublesQuotes()
    {
        Assert.Equal("\"plain\"", CsvText.Quote("plain"));
        Assert.Equal("\"say \"\"hi\"\"\"", CsvText.Quote("say \"hi\""));
        Assert.Equal("\"\"", CsvText.Quote(null!));
    }
}

public class NvidiaSmiTests
{
    [Fact]
    public void SplitCsvRowTrimsColumns()
    {
        var parts = NvidiaSmi.SplitCsvRow("0, NVIDIA RTX, GPU-abcd1234efgh, 55 %");

        Assert.Equal(new[] { "0", "NVIDIA RTX", "GPU-abcd1234efgh", "55 %" }, parts);
    }

    [Fact]
    public void ReadDoubleStripsUnitAndFallsBackToZero()
    {
        var parts = new[] { "55 %", "[N/A]", "1234 MiB" };

        Assert.Equal(55, NvidiaSmi.ReadDouble(parts, 0, "%"));
        Assert.Equal(0, NvidiaSmi.ReadDouble(parts, 1, "%"));
        Assert.Equal(1234, NvidiaSmi.ReadDouble(parts, 2, "MiB"));
        Assert.Equal(0, NvidiaSmi.ReadDouble(parts, 9, "%"));
    }

    [Fact]
    public void CreateDeviceIdentityUsesUuidSuffixForSerial()
    {
        var identity = NvidiaSmi.CreateDeviceIdentity("0", "NVIDIA RTX", "GPU-abcd1234efgh");

        Assert.Equal("NVIDIA", identity.VendorId);
        Assert.Equal("GPU-abcd1234efgh", identity.DeviceId);
        Assert.Equal("NVIDIA RTX", identity.Name);
        Assert.Equal("SN-GPU-0-1234efgh", identity.SerialNumber);
    }

    [Fact]
    public void EnumerateCsvRowsSkipsShortAndBlankRows()
    {
        var rows = NvidiaSmi.EnumerateCsvRows("0, a, b\n\nshort\n1, c, d", 3);

        Assert.Collection(
            rows,
            first => Assert.Equal("0", first[0]),
            second => Assert.Equal("1", second[0]));
    }
}
