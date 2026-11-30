using PseSignalDesk.Domain.Services;

namespace PseSignalDesk.Tests.Domain;

public sealed class PseCorporateGroupCatalogTests
{
    [Theory]
    [InlineData("SM", "SM Group")]
    [InlineData("smph", "SM Group")]
    [InlineData("BDO", "SM Group")]
    [InlineData("CBC", "SM Group")]
    [InlineData("AC", "Ayala Group")]
    [InlineData("BPI", "Ayala Group")]
    [InlineData("ALI", "Ayala Group")]
    [InlineData("SMC", "San Miguel Group")]
    [InlineData("AEV", "Aboitiz Group")]
    [InlineData("JGS", "Gokongwei Group")]
    [InlineData("TEL", "MVP Group")]
    [InlineData("GTCAP", "GT Capital Group")]
    [InlineData("AGI", "Alliance Global Group")]
    [InlineData("VLL", "Villar Group")]
    [InlineData("FLI", "Filinvest Group")]
    [InlineData("DMC", "DMCI Group")]
    public void GroupFor_resolves_known_pse_conglomerates_case_insensitively(string ticker, string expectedGroup)
    {
        Assert.Equal(expectedGroup, PseCorporateGroupCatalog.GroupFor(ticker));
    }

    [Theory]
    [InlineData("ICT")]
    [InlineData("JFC")]
    [InlineData("PLUS")]
    [InlineData("")]
    [InlineData(null)]
    public void GroupFor_returns_null_for_standalone_or_blank_tickers(string? ticker)
    {
        Assert.Null(PseCorporateGroupCatalog.GroupFor(ticker));
    }
}
