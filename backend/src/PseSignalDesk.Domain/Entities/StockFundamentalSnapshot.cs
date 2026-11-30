namespace PseSignalDesk.Domain.Entities;

/// <summary>
/// Exchange-reported corporate fundamentals, share structure and point-in-time valuation
/// multiples parsed from PSE Edge (<c>stockData.do</c> + <c>financial_reports_view.do</c>).
/// Stored in its own table rather than on <see cref="StockDailyMetric"/> so quarterly reports
/// are not duplicated per daily bar and daily technical snapshots stay untouched.
/// </summary>
public class StockFundamentalSnapshot
{
    public int Id { get; set; }

    public string Ticker { get; set; } = string.Empty;

    public DateOnly AsOfDate { get; set; }

    public DateTime FetchedAtUtc { get; set; }

    // From stockData.do
    public decimal? MarketCapPhp { get; set; }

    public long? OutstandingShares { get; set; }

    public decimal? FreeFloatPct { get; set; }

    public decimal? ForeignOwnershipLimitPct { get; set; }

    // From financial_reports_view.do (raw reported scale)
    public string ReportingCurrency { get; set; } = string.Empty;

    public decimal ReportingUnitScale { get; set; } = 1m;

    public DateOnly? AnnualPeriodEnd { get; set; }

    public DateOnly? QuarterlyPeriodEnd { get; set; }

    public decimal? AnnualRevenue { get; set; }

    public decimal? PriorAnnualRevenue { get; set; }

    public decimal? AnnualNetIncomeParent { get; set; }

    public decimal? PriorAnnualNetIncomeParent { get; set; }

    public decimal? AnnualEpsBasic { get; set; }

    public decimal? AnnualEpsDiluted { get; set; }

    public decimal? QuarterlyRevenue3m { get; set; }

    public decimal? PriorQuarterlyRevenue3m { get; set; }

    public decimal? YtdRevenue { get; set; }

    public decimal? PriorYtdRevenue { get; set; }

    public decimal? QuarterlyNetIncomeParent3m { get; set; }

    public decimal? PriorQuarterlyNetIncomeParent3m { get; set; }

    public decimal? YtdNetIncomeParent { get; set; }

    public decimal? PriorYtdNetIncomeParent { get; set; }

    public decimal? YtdEpsBasic { get; set; }

    public decimal? PriorYtdEpsBasic { get; set; }

    public decimal? YtdEpsDiluted { get; set; }

    public decimal? PriorYtdEpsDiluted { get; set; }

    public decimal? TotalAssets { get; set; }

    public decimal? TotalLiabilities { get; set; }

    public decimal? StockholdersEquityParent { get; set; }

    public decimal? BookValuePerShare { get; set; }

    // Derived point-in-time PHP multiples and quality ratios (null when stale, negative or unconvertible)
    public decimal? TtmEpsPhp { get; set; }

    public decimal? BookValuePerSharePhp { get; set; }

    public decimal? PeRatio { get; set; }

    public decimal? PbRatio { get; set; }

    public decimal? RoePct { get; set; }

    public decimal? NetMarginPct { get; set; }

    public decimal? LiabilitiesToEquity { get; set; }

    public decimal? RevenueGrowthYoYPct { get; set; }

    public decimal? NetIncomeGrowthYoYPct { get; set; }
}
