namespace PseSignalDesk.Domain.Services;

/// <summary>
/// Pure lookup mapping PSE issuers to their controlling corporate conglomerate group so
/// portfolio risk governance prevents hidden concentration across distinct sector labels
/// (e.g., holding SM + SMPH + BDO in one book). Unaffiliated issuers return <c>null</c>.
/// </summary>
public static class PseCorporateGroupCatalog
{
    public const int DefaultMaxPositionsPerGroup = 2;
    public const decimal DefaultMaxGroupExposurePct = 35.0m;

    private static readonly IReadOnlyDictionary<string, string[]> GroupMembers =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["SM Group"] = new[] { "SM", "SMPH", "BDO", "CBC" },
            ["Ayala Group"] = new[] { "AC", "ALI", "BPI", "GLO", "ACEN", "AREIT", "IMI", "ALLHC" },
            ["San Miguel Group"] = new[] { "SMC", "FB", "GSMI", "PCOR" },
            ["Aboitiz Group"] = new[] { "AEV", "AP", "UBP" },
            ["Gokongwei Group"] = new[] { "JGS", "URC", "RLC", "CEB", "RRHI", "RCR" },
            ["MVP Group"] = new[] { "TEL", "MER", "PX" },
            ["GT Capital Group"] = new[] { "GTCAP", "MBT" },
            ["Alliance Global Group"] = new[] { "AGI", "MEG", "EMI", "MREIT" },
            ["Villar Group"] = new[] { "VLL", "VREIT" },
            ["Filinvest Group"] = new[] { "FLI", "EW", "FILRT" },
            ["DMCI Group"] = new[] { "DMC", "SCC" }
        };

    private static readonly IReadOnlyDictionary<string, string> TickerToGroup = BuildTickerMap();

    private static IReadOnlyDictionary<string, string> BuildTickerMap()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (group, tickers) in GroupMembers)
        {
            foreach (var ticker in tickers)
            {
                map[ticker] = group;
            }
        }

        return map;
    }

    public static string? GroupFor(string? ticker)
    {
        var normalized = (ticker ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length == 0)
        {
            return null;
        }

        return TickerToGroup.TryGetValue(normalized, out var group) ? group : null;
    }

    public static IReadOnlyList<string> TickersInGroup(string? group)
    {
        var normalized = (group ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return Array.Empty<string>();
        }

        return GroupMembers.TryGetValue(normalized, out var members)
            ? members
            : Array.Empty<string>();
    }
}
