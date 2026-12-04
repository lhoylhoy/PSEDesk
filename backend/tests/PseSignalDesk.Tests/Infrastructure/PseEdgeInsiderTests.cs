using PseSignalDesk.Domain.Enums;
using PseSignalDesk.Infrastructure.MarketData;
using PseSignalDesk.Infrastructure.MarketData.PseEdge;

namespace PseSignalDesk.Tests.Infrastructure;

public sealed class PseEdgeInsiderTests
{
    [Fact]
    public void ExtractDownloadHtmlFileId_reads_iframe_file_id()
    {
        const string viewer = """
            <iframe id="viewContents" src="/downloadHtml.do?file_id=1996110"></iframe>
            """;

        Assert.Equal("1996110", PseEdgeInsiderSource.ExtractDownloadHtmlFileId(viewer));
        Assert.Null(PseEdgeInsiderSource.ExtractDownloadHtmlFileId("<div>no attachment</div>"));
    }

    [Fact]
    public void ParseForm13_1Html_reads_acquisitions_disposals_and_skips_preferreds()
    {
        const string html = """
            <table>
              <tr><td>Name of Person</td><td>Antonio Chua Poe Eng (through Honeyworth Corporation)</td></tr>
              <tr><td>Position/Designation</td><td>Director</td></tr>
            </table>
            <table>
              <tr>
                <th>Type of Security / Stock Symbol</th>
                <th>Date of Transaction</th>
                <th>Number of Shares</th>
                <th>(A) or (D)</th>
                <th>Price per Share</th>
                <th>Ownership Form</th>
                <th>Nature</th>
              </tr>
              <tr>
                <td>JFC - Common</td>
                <td>Nov 26, 2026</td>
                <td>50,000</td>
                <td>A</td>
                <td>142.00</td>
                <td>I</td>
                <td>through Honeyworth Corporation</td>
              </tr>
              <tr>
                <td>JFCPB - Preferred</td>
                <td>Nov 26, 2026</td>
                <td>10,000</td>
                <td>A</td>
                <td>1000.00</td>
                <td>D</td>
                <td>Preferred coupon shares</td>
              </tr>
              <tr>
                <td>JFC</td>
                <td>Nov 25, 2026</td>
                <td>5,000</td>
                <td>D</td>
                <td>--</td>
                <td>D</td>
                <td>Direct</td>
              </tr>
            </table>
            """;

        var rows = PseEdgeInsiderSource.ParseForm13_1Html(
            html,
            "JFC",
            "9c7a3d249ad0fc2764d70b69f0a3140b",
            new DateOnly(2026, 11, 27));

        Assert.Equal(2, rows.Count);

        Assert.Equal("JFC", rows[0].Ticker);
        Assert.Equal(1, rows[0].RowOrdinal);
        Assert.Equal("Antonio Chua Poe Eng (through Honeyworth Corporation)", rows[0].InsiderName);
        Assert.Equal("Director", rows[0].InsiderRole);
        Assert.Equal(InsiderTransactionDirection.ACQUIRED, rows[0].Direction);
        Assert.Equal(50_000L, rows[0].Shares);
        Assert.Equal(142.00m, rows[0].PricePerSharePhp);
        Assert.Equal(7_100_000.00m, rows[0].TotalValuePhp);
        Assert.Equal("INDIRECT", rows[0].OwnershipForm);
        Assert.Equal(new DateOnly(2026, 11, 26), rows[0].TransactionDate);

        Assert.Equal(2, rows[1].RowOrdinal);
        Assert.Equal(InsiderTransactionDirection.DISPOSED, rows[1].Direction);
        Assert.Equal(5_000L, rows[1].Shares);
        Assert.Null(rows[1].PricePerSharePhp);
        Assert.Null(rows[1].TotalValuePhp);
        Assert.Equal("DIRECT", rows[1].OwnershipForm);
    }
}
