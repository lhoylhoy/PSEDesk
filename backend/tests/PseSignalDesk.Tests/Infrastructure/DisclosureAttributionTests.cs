using PseSignalDesk.Infrastructure.MarketData;

namespace PseSignalDesk.Tests.Infrastructure;

/// <summary>
/// Attribution scores every filing against the whole listed universe, so the ordinary case is a
/// headline that names one company and token-matches several others. These tests pin that ranking —
/// and the crash that used to happen the moment two names matched, when the winner was taken with
/// <c>Max(entry =&gt; entry.Match)</c> over a value record that is not <c>IComparable</c>. That
/// exception ("At least one object must implement IComparable") killed every live run at
/// <c>PseMarketDataProvider.AttributeFilings</c> before a single book was stored.
/// </summary>
public sealed class DisclosureAttributionTests
{
    private static readonly DateOnly Published = new(2026, 12, 11);

    private static PseTickerInfo Name(string ticker, string companyName) =>
        new(ticker, $"{ticker}.PS", companyName, "Industrials");

    [Fact]
    public void A_headline_that_matches_two_names_is_kept_by_the_longest_phrase_and_does_not_throw()
    {
        // The documented example: "San Miguel Food and Beverage" beats the shorter "San Miguel" of
        // its parent, and the parent is a real tier-3 match too — two matches is what used to throw.
        var parent = Name("SMC", "San Miguel Corporation");
        var child = Name("SMFB", "San Miguel Food and Beverage, Inc.");
        var filing = new PseMarketDataProvider.RawFiling(
            Published,
            "San Miguel Food and Beverage, Inc. declares cash dividends");

        var attributed = PseMarketDataProvider.AttributeFilings(
            new[] { filing },
            new[] { parent, child });

        Assert.Equal(new[] { "SMFB" }, attributed.Keys);
        Assert.Equal(filing, attributed["SMFB"].Single());
    }

    [Fact]
    public void A_phrase_match_beats_a_bare_ticker_token()
    {
        // "PRIME" appears as a standalone token and is a tier-2 match; the company phrase is tier 3,
        // so the name whose own ticker literally appears in the headline still loses.
        var prime = Name("PRIME", "Prime Infrastructure Capital, Inc.");
        var smPrime = Name("SMPH", "SM Prime Holdings, Inc.");
        var filing = new PseMarketDataProvider.RawFiling(
            Published,
            "SM Prime Holdings, Inc. approves a new mall budget");

        var attributed = PseMarketDataProvider.AttributeFilings(
            new[] { filing },
            new[] { prime, smPrime });

        Assert.Equal(new[] { "SMPH" }, attributed.Keys);
    }

    [Fact]
    public void Two_names_matched_equally_both_keep_the_filing()
    {
        // The tie is exact (same tier, same phrase length), so the filing is not silently handed to
        // whichever name happened to be listed first.
        var first = Name("AAA", "Prime Holdings, Inc.");
        var second = Name("BBB", "Prime Holdings, Inc.");
        var filing = new PseMarketDataProvider.RawFiling(
            Published,
            "Prime Holdings, Inc. announces a stock dividend");

        var attributed = PseMarketDataProvider.AttributeFilings(
            new[] { filing },
            new[] { first, second });

        Assert.Equal(2, attributed.Count);
        Assert.Equal(filing, attributed["AAA"].Single());
        Assert.Equal(filing, attributed["BBB"].Single());
    }

    [Fact]
    public void A_headline_nobody_matches_is_attributed_to_nobody()
    {
        var jollibee = Name("JFC", "Jollibee Foods Corporation");
        var filing = new PseMarketDataProvider.RawFiling(
            Published,
            "Treasury shares report dated 11 December 2026");

        var attributed = PseMarketDataProvider.AttributeFilings(new[] { filing }, new[] { jollibee });

        Assert.Empty(attributed);
    }

    [Fact]
    public void One_unattributable_filing_does_not_stop_the_next_one()
    {
        var jollibee = Name("JFC", "Jollibee Foods Corporation");
        var unmatched = new PseMarketDataProvider.RawFiling(
            Published,
            "Treasury shares report dated 11 December 2026");
        var matched = new PseMarketDataProvider.RawFiling(
            Published,
            "Jollibee Foods Corporation opens two new stores");

        var attributed = PseMarketDataProvider.AttributeFilings(
            new[] { unmatched, matched },
            new[] { jollibee });

        var kept = attributed["JFC"].Single();
        Assert.Equal(matched, kept);
    }
}
