using PseSignalDesk.Domain.Services;

namespace PseSignalDesk.Tests.Domain;

/// <summary>
/// audit A-11. The fixed-date list covers every year on its own, but the movable observances —
/// Chinese New Year, Holy Week, both Eids, National Heroes Day — are a hand-maintained table of
/// proclamations. From the year after its last entry the desk would treat those days as ordinary
/// sessions, so the calendar needs a maintenance tripwire, not just a comment.
/// </summary>
public sealed class PseTradingSessionRulesTests
{
    [Fact]
    public void Movable_holidays_cover_next_year_so_the_annual_review_cannot_be_forgotten()
    {
        var required = ManilaToday().Year + 1;

        Assert.True(
            PseTradingSessionRules.MovableHolidayYears.Contains(required),
            $"PseTradingSessionRules.MovableHolidays has no entry for {required}. From that year the " +
            "calendar falls back to the eleven fixed dates and would treat Chinese New Year, Holy Week " +
            "and both Eids as trading days. Review the Malacañang proclamations every January and add " +
            "the year's dates to the table.");
    }

    [Fact]
    public void A_year_without_proclamations_still_gets_the_fixed_dates()
    {
        var holidays = PseTradingSessionRules.GetHolidays(2099);

        Assert.Contains(new DateOnly(2099, 1, 1), holidays);
        Assert.Contains(new DateOnly(2099, 6, 12), holidays);
        Assert.Contains(new DateOnly(2099, 12, 25), holidays);
        Assert.Contains(new DateOnly(2099, 12, 31), holidays);

        // No movable entry means no Holy Week: the fallback is honest about what it does not know.
        Assert.DoesNotContain(new DateOnly(2099, 4, 3), holidays);
    }

    [Fact]
    public void Weekends_and_declared_holidays_are_not_trading_days()
    {
        Assert.False(PseTradingSessionRules.IsTradingDay(new DateOnly(2026, 11, 28)));  // Saturday
        Assert.False(PseTradingSessionRules.IsTradingDay(new DateOnly(2026, 11, 29)));  // Sunday
        Assert.False(PseTradingSessionRules.IsTradingDay(new DateOnly(2026, 12, 25)));  // Christmas
        Assert.False(PseTradingSessionRules.IsTradingDay(new DateOnly(2026, 4, 3)));    // Good Friday
        Assert.True(PseTradingSessionRules.IsTradingDay(new DateOnly(2026, 11, 27)));   // Friday
    }

    [Fact]
    public void The_movable_table_is_sorted_and_free_of_duplicate_years()
    {
        var years = PseTradingSessionRules.MovableHolidayYears;

        Assert.NotEmpty(years);
        Assert.Equal(years.Count, years.Distinct().Count());
        Assert.Equal(years.OrderBy(year => year), years);
    }

    /// <summary>The Philippines has no daylight saving, so a fixed UTC+8 is exact.</summary>
    private static DateTimeOffset ManilaToday() =>
        DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8));
}
