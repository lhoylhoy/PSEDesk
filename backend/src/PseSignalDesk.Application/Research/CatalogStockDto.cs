namespace PseSignalDesk.Application.Research;

/// <summary>
/// One listed PSE name, exposed so an everyday investor can look a stock up by the company
/// name they know ("Jollibee", "SM Prime") instead of memorising the ticker. It carries no
/// prices, sizes or odds: it is metadata only — the exchange's own name, symbol and sector for
/// every equity it lists — and every number still comes from the live feed and the desk's engine.
/// </summary>
public sealed record CatalogStockDto(string Ticker, string CompanyName, string Sector);
