using PseSignalDesk.Infrastructure.MarketData;
using PseSignalDesk.Infrastructure.MarketData.PseEdge;

namespace PseSignalDesk.Tests.Infrastructure;

public sealed class PseEdgeFundamentalsTests
{
    [Fact]
    public void ParseStockDataHtml_extracts_market_cap_shares_float_and_foreign_limit()
    {
        const string html = """
            <table>
              <tr><th>Status</th><td>Open</td><th>Market Capitalization</th><td>159,139,491,448.00</td></tr>
              <tr><th>Issue Type</th><td>Common</td><th>Outstanding Shares</th><td>1,120,700,644</td></tr>
              <tr><th>Board Lot</th><td>10</td><th>Free Float Level(%)</th><td>45.65%</td></tr>
              <tr><th>Par Value</th><td>1.00</td><th>Foreign Ownership Limit(%)</th><td>100%</td></tr>
            </table>
            """;

        var parsed = PseEdgeFundamentalsSource.ParseStockDataHtml(html);

        Assert.NotNull(parsed);
        Assert.Equal(159_139_491_448.00m, parsed!.MarketCapPhp);
        Assert.Equal(1_120_700_644L, parsed.OutstandingShares);
        Assert.Equal(45.65m, parsed.FreeFloatPct);
        Assert.Equal(100m, parsed.ForeignOwnershipLimitPct);
    }

    [Fact]
    public void ParseFinancialReportsHtml_reads_jfc_php_in_thousands_with_lagging_annual()
    {
        const string html = """
            <h3>Annual</h3>
            <p>For the fiscal year ended : Dec 31, 2023 Currency(and units, if applicable) : PHP (In Thousands)</p>
            <table>
              <tr><th>Item</th><th>Current Year</th><th>Previous Year</th></tr>
              <tr><td>Total Assets</td><td>282,996,207</td><td>263,550,894</td></tr>
              <tr><td>Total Liabilities</td><td>203,714,022</td><td>168,983,475</td></tr>
              <tr><td>Stockholders' Equity - Parent</td><td>78,386,945</td><td>73,038,833</td></tr>
              <tr><td>Book Value Per Share</td><td>62.71</td><td>73.78</td></tr>
            </table>
            <table>
              <tr><th>Item</th><th>Current Year</th><th>Previous Year</th></tr>
              <tr><td>Gross Revenue</td><td>308,012,332</td><td>272,051,854</td></tr>
              <tr><td>Net Income/(Loss) Attributable to Parent</td><td>10,871,634</td><td>10,316,529</td></tr>
              <tr><td>Earnings/(Loss) Per Share (Basic)</td><td>9.39</td><td>8.85</td></tr>
              <tr><td>Earnings/(Loss) Per Share (Diluted)</td><td>9.36</td><td>8.83</td></tr>
            </table>
            <h3>Quarterly</h3>
            <p>For the period ended : Sep 30, 2026 Currency(and units, if applicable) : PHP (In Thousands)</p>
            <table>
              <tr><th>Item</th><th>Period Ended</th><th>Fiscal Year Ended(Audited)</th></tr>
              <tr><td>Total Assets</td><td>294,945,947</td><td>282,996,207</td></tr>
              <tr><td>Total Liabilities</td><td>209,100,813</td><td>203,714,022</td></tr>
              <tr><td>Stockholders' Equity - Parent</td><td>85,385,275</td><td>78,386,945</td></tr>
              <tr><td>Book Value Per Share</td><td>68.57</td><td>62.71</td></tr>
            </table>
            <table>
              <tr><th>Item</th><th>Current Year (3 Months)</th><th>Previous Year (3 Months)</th><th>Current Year-To-Date</th><th>Previous Year-To-Date</th></tr>
              <tr><td>Gross Revenue</td><td>88,941,339</td><td>77,378,002</td><td>252,559,660</td><td>226,273,495</td></tr>
              <tr><td>Net Income/(Loss) Attributable to Parent</td><td>3,259,015</td><td>3,033,564</td><td>8,126,290</td><td>8,650,192</td></tr>
              <tr><td>Earnings/(Loss) Per Share (Basic)</td><td>2.83</td><td>2.63</td><td>7.01</td><td>7.48</td></tr>
              <tr><td>Earnings/(Loss) Per Share (Diluted)</td><td>2.83</td><td>2.62</td><td>7.01</td><td>7.46</td></tr>
            </table>
            """;

        var parsed = PseEdgeFundamentalsSource.ParseFinancialReportsHtml(html);

        Assert.NotNull(parsed);
        Assert.Equal("PHP", parsed!.ReportingCurrency);
        Assert.Equal(1_000m, parsed.ReportingUnitScale);
        Assert.Equal(new DateOnly(2023, 12, 31), parsed.AnnualPeriodEnd);
        Assert.Equal(new DateOnly(2026, 9, 30), parsed.QuarterlyPeriodEnd);
        Assert.Equal(252_559_660_000m, parsed.YtdRevenue);
        Assert.Equal(226_273_495_000m, parsed.PriorYtdRevenue);
        Assert.Equal(8_126_290_000m, parsed.YtdNetIncomeParent);
        Assert.Equal(68.57m, parsed.BookValuePerShare);
        Assert.Equal(9.36m, parsed.AnnualEpsDiluted);
        Assert.Equal(7.01m, parsed.YtdEpsDiluted);
        Assert.Equal(7.46m, parsed.PriorYtdEpsDiluted);
    }

    [Fact]
    public void ParseFinancialReportsHtml_handles_millions_usd_and_negative_parentheses()
    {
        const string html = """
            <p>For the fiscal year ended : Dec 31, 2025 Currency(and units, if applicable) : USD (in Millions)</p>
            <table>
              <tr><th>Item</th><th>Current Year</th><th>Previous Year</th></tr>
              <tr><td>Total Liabilities</td><td>4,787</td><td>4,298</td></tr>
              <tr><td>Stockholders' Equity - Parent</td><td>641</td><td>574</td></tr>
              <tr><td>Book Value Per Share</td><td>1.19</td><td>1.07</td></tr>
            </table>
            <table>
              <tr><th>Item</th><th>Current Year</th><th>Previous Year</th></tr>
              <tr><td>Gross Revenue</td><td>379</td><td>349</td></tr>
              <tr><td>Net Income/(Loss) Attributable to Parent</td><td>(12.50)</td><td>82.00</td></tr>
              <tr><td>Earnings/(Loss) Per Share (Basic)</td><td>(0.05)</td><td>0.30</td></tr>
            </table>
            """;

        var parsed = PseEdgeFundamentalsSource.ParseFinancialReportsHtml(html);

        Assert.NotNull(parsed);
        Assert.Equal("USD", parsed!.ReportingCurrency);
        Assert.Equal(1_000_000m, parsed.ReportingUnitScale);
        Assert.Equal(-12_500_000m, parsed.AnnualNetIncomeParent);
        Assert.Equal(-0.05m, parsed.AnnualEpsBasic);
        Assert.Equal(1.19m, parsed.BookValuePerShare);
    }

    [Fact]
    public void ParseFinancialReportsHtml_handles_mixed_annual_and_quarterly_unit_scales()
    {
        // Live ICT case: Annual reports in bare "US Dollar" while Quarterly reports in "US Dollar in Thousands".
        const string html = """
            <p>For the fiscal year ended : Dec 31, 2025 Currency(and units, if applicable) : US Dollar</p>
            <table>
              <tr><th>Item</th><th>Current Year</th><th>Previous Year</th></tr>
              <tr><td>Stockholders' Equity - Parent</td><td>2,122,274,877</td><td>1,569,672,534</td></tr>
            </table>
            <table>
              <tr><th>Item</th><th>Current Year</th><th>Previous Year</th></tr>
              <tr><td>Gross Revenue</td><td>3,234,704,222</td><td>2,739,524,184</td></tr>
              <tr><td>Net Income/(Loss) Attributable to Parent</td><td>1,048,139,715</td><td>849,798,990</td></tr>
              <tr><td>Earnings/(Loss) Per Share (Diluted)</td><td>0.51</td><td>0.40</td></tr>
            </table>
            <p>For the period ended : Sep 30, 2026 Currency(and units, if applicable) : US Dollar in Thousands</p>
            <table>
              <tr><th>Item</th><th>Period Ended</th><th>Fiscal Year Ended(Audited)</th></tr>
              <tr><td>Stockholders' Equity - Parent</td><td>2,175,968</td><td>2,122,275</td></tr>
              <tr><td>Book Value Per Share</td><td>1.39</td><td>1.23</td></tr>
            </table>
            <table>
              <tr><th>Item</th><th>Current Year (3 Months)</th><th>Previous Year (3 Months)</th><th>Current Year-To-Date</th><th>Previous Year-To-Date</th></tr>
              <tr><td>Gross Revenue</td><td>984,053</td><td>827,735</td><td>2,903,890</td><td>2,337,784</td></tr>
              <tr><td>Net Income/(Loss) Attributable to Parent</td><td>308,904</td><td>267,722</td><td>898,887</td><td>751,563</td></tr>
              <tr><td>Earnings/(Loss) Per Share (Diluted)</td><td>0.15</td><td>0.13</td><td>0.44</td><td>0.37</td></tr>
            </table>
            """;

        var parsed = PseEdgeFundamentalsSource.ParseFinancialReportsHtml(html);

        Assert.NotNull(parsed);
        Assert.Equal("USD", parsed!.ReportingCurrency);
        Assert.Equal(1_048_139_715m, parsed.AnnualNetIncomeParent);
        Assert.Equal(2_175_968_000m, parsed.StockholdersEquityParent);
        Assert.Equal(2_903_890_000m, parsed.YtdRevenue);
    }

    [Fact]
    public void ParseFinancialReportsHtml_returns_null_on_no_data()
    {
        Assert.Null(PseEdgeFundamentalsSource.ParseFinancialReportsHtml("<div>no data.</div>"));
        Assert.Null(PseEdgeFundamentalsSource.ParseFinancialReportsHtml(string.Empty));
    }
}
