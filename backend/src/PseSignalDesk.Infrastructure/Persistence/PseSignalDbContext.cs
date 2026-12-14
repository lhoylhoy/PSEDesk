using Microsoft.EntityFrameworkCore;
using PseSignalDesk.Domain.Entities;
using PseSignalDesk.Domain.Services;

namespace PseSignalDesk.Infrastructure.Persistence;

/// <summary>
/// EF Core SQLite context for every persisted artefact: daily snapshots, per-ticker
/// metrics, signal runs, the ranked items and the drop explanations.
/// </summary>
public class PseSignalDbContext : DbContext
{
    public PseSignalDbContext(DbContextOptions<PseSignalDbContext> options) : base(options)
    {
    }

    public DbSet<DailyMarketSnapshot> DailyMarketSnapshots => Set<DailyMarketSnapshot>();

    public DbSet<StockDailyMetric> StockDailyMetrics => Set<StockDailyMetric>();

    public DbSet<SignalRun> SignalRuns => Set<SignalRun>();

    public DbSet<SignalItem> SignalItems => Set<SignalItem>();

    public DbSet<SignalDrop> SignalDrops => Set<SignalDrop>();

    public DbSet<SignalFunnelEntry> SignalFunnelEntries => Set<SignalFunnelEntry>();

    public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();

    public DbSet<KnowledgeChunk> KnowledgeChunks => Set<KnowledgeChunk>();

    public DbSet<PortfolioAccount> PortfolioAccounts => Set<PortfolioAccount>();

    public DbSet<PortfolioTrade> PortfolioTrades => Set<PortfolioTrade>();

    public DbSet<TrainedHorizonModel> TrainedHorizonModels => Set<TrainedHorizonModel>();

    public DbSet<StockFundamentalSnapshot> StockFundamentalSnapshots => Set<StockFundamentalSnapshot>();

    public DbSet<InsiderTransaction> InsiderTransactions => Set<InsiderTransaction>();

    public DbSet<MacroCalendarEvent> MacroCalendarEvents => Set<MacroCalendarEvent>();

    public DbSet<TickerResearchNote> TickerResearchNotes => Set<TickerResearchNote>();

    /// <summary>Persisted walk-forward LLM-versus-Quant benchmarks, newest first per horizon.</summary>
    public DbSet<PromptEvalRun> PromptEvalRuns => Set<PromptEvalRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DailyMarketSnapshot>(entity =>
        {
            entity.ToTable("DailyMarketSnapshots");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TradeDate).IsUnique();
            entity.Property(e => e.TradeDate).IsRequired();
            entity.Property(e => e.MarketRegime).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.RegimeNote).HasMaxLength(900).IsRequired();
            entity.Property(e => e.SectorRotationJson).HasMaxLength(4000);
            // The benchmark's own move for the session. Stored as a return, not a level, because the
            // PSEi history feed is dark and the index proxy re-bases on every fetch — proxy levels
            // are not comparable across sessions, proxy returns are. Nullable: a session fetched
            // before this column existed reports nothing rather than a fabricated flat tape.
            entity.Property(e => e.IndexReturn1dPct).HasPrecision(9, 4);
        });

        modelBuilder.Entity<StockDailyMetric>(entity =>
        {
            entity.ToTable("StockDailyMetrics");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Ticker).HasMaxLength(16).IsRequired();
            entity.Property(e => e.CompanyName).HasMaxLength(160).IsRequired();
            entity.Property(e => e.Sector).HasMaxLength(80).IsRequired();
            entity.Property(e => e.RecentDisclosuresJson).IsRequired();

            // Robust liquidity columns. Decimal precision is explicit because SQLite ignores it
            // but a future PostgreSQL target will not.
            entity.Property(e => e.AvgTurnover20dPhp).HasPrecision(18, 2);
            entity.Property(e => e.MedianTurnover20dPhp).HasPrecision(18, 2);
            entity.Property(e => e.WeinsteinStage).HasMaxLength(16);
            entity.Property(e => e.BarrierStatsJson).HasMaxLength(2000);
            entity.HasIndex(e => new { e.TradeDate, e.Ticker }).IsUnique();
            entity.HasIndex(e => e.Ticker);
        });

        modelBuilder.Entity<KnowledgeDocument>(entity =>
        {
            entity.ToTable("KnowledgeDocuments");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Slug).HasMaxLength(160).IsRequired();
            entity.Property(e => e.Title).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Source).HasMaxLength(16).IsRequired();
            entity.Property(e => e.SourcePath).HasMaxLength(400).IsRequired();
            entity.Property(e => e.HorizonsCsv).HasMaxLength(64).IsRequired();
            entity.Property(e => e.CategoriesCsv).HasMaxLength(160).IsRequired();
            entity.Property(e => e.TickersCsv).HasMaxLength(200).HasDefaultValue(string.Empty).IsRequired();
            entity.Property(e => e.ContentHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(e => e.Slug).IsUnique();
            entity.HasIndex(e => e.Source);

            entity.HasMany(e => e.Chunks)
                .WithOne(c => c.Document)
                .HasForeignKey(c => c.KnowledgeDocumentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KnowledgeChunk>(entity =>
        {
            entity.ToTable("KnowledgeChunks");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SectionTitle).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Reference).HasMaxLength(240).IsRequired();
            entity.Property(e => e.Content).IsRequired();
            entity.Property(e => e.HorizonsCsv).HasMaxLength(64).IsRequired();
            entity.Property(e => e.CategoriesCsv).HasMaxLength(160).IsRequired();
            entity.Property(e => e.TickersCsv).HasMaxLength(200).HasDefaultValue(string.Empty).IsRequired();
            entity.HasIndex(e => e.Reference).IsUnique();
            entity.HasIndex(e => e.KnowledgeDocumentId);
        });

        modelBuilder.Entity<SignalRun>(entity =>
        {
            entity.ToTable("SignalRuns");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Horizon).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.RawModelResponseJson).IsRequired();
            entity.Property(e => e.RecommendedCashPct).HasDefaultValue(0m);
            entity.Property(e => e.EngineName).HasMaxLength(128).HasDefaultValue(string.Empty);
            entity.Property(e => e.ModelName).HasMaxLength(128).HasDefaultValue(string.Empty);
            entity.Property(e => e.PromptHash).HasMaxLength(64).HasDefaultValue(string.Empty);
            entity.Property(e => e.ModelTemperature).HasDefaultValue(0m);
            entity.Property(e => e.ModelRetryCount).HasDefaultValue(0);
            entity.Property(e => e.ModelLatencyMs).HasDefaultValue(0);
            entity.Property(e => e.PromptCharacters).HasDefaultValue(0);
            entity.Property(e => e.SchemaConstrained).HasDefaultValue(false);
            entity.Property(e => e.FastExtractionApplied).HasDefaultValue(false);
            entity.Property(e => e.PromptBatchId).HasMaxLength(64);
            entity.Property(e => e.PromptBatchSize).HasDefaultValue(1);
            // Which pricing rules issued this book. Existing rows default to the empty string — the
            // "unversioned" stamp — instead of today's version: a backfilled stamp would claim the
            // old rows were priced by rules they predate, which is exactly the confusion the column
            // exists to prevent.
            entity.Property(e => e.PricingRuleVersion)
                .HasMaxLength(32)
                .HasDefaultValue(PricingRules.Unversioned)
                .IsRequired();
            entity.HasIndex(e => new { e.RunDate, e.Horizon, e.CreatedAtUtc });

            entity.HasMany(e => e.Items)
                .WithOne(i => i.SignalRun)
                .HasForeignKey(i => i.SignalRunId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.Drops)
                .WithOne(d => d.SignalRun)
                .HasForeignKey(d => d.SignalRunId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.Funnel)
                .WithOne(f => f.SignalRun)
                .HasForeignKey(f => f.SignalRunId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SignalItem>(entity =>
        {
            entity.ToTable("SignalItems");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Ticker).HasMaxLength(16).IsRequired();
            entity.Property(e => e.DriftStatus).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.Thesis).HasMaxLength(2000).IsRequired();
            entity.Property(e => e.DeviationReason).HasMaxLength(1000).IsRequired();
            entity.Property(e => e.CitedReferencesJson).HasMaxLength(600).IsRequired();
            entity.Property(e => e.EdgeVerdict).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.BearCase).HasMaxLength(400).IsRequired();
            entity.Property(e => e.OutcomeStatus).HasConversion<string>().HasMaxLength(16).IsRequired();
            // The longest diagnosis name (TRAP_FILED_AFTER_ENTRY) is 22 characters, so 32 leaves
            // room for a future cause without another migration's width argument.
            entity.Property(e => e.OutcomeCause).HasConversion<string>().HasMaxLength(32).IsRequired();
            // The pick's own stamp, copied from its run at write time. It is duplicated on purpose:
            // a pick is graded as an individual claim, and the scorecard must be able to exclude one
            // legacy row without discarding the rest of its book.
            entity.Property(e => e.PricingRuleVersion)
                .HasMaxLength(32)
                .HasDefaultValue(PricingRules.Unversioned)
                .IsRequired();
            entity.HasIndex(e => new { e.SignalRunId, e.Rank }).IsUnique();
            entity.HasIndex(e => e.Ticker);
            entity.HasIndex(e => e.OutcomeStatus);
        });

        modelBuilder.Entity<SignalDrop>(entity =>
        {
            entity.ToTable("SignalDrops");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Ticker).HasMaxLength(16).IsRequired();
            entity.Property(e => e.DropCategory).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.Reason).HasMaxLength(1000).IsRequired();
            entity.HasIndex(e => e.Ticker);
        });

        modelBuilder.Entity<SignalFunnelEntry>(entity =>
        {
            entity.ToTable("SignalFunnelEntries");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Ticker).HasMaxLength(16).IsRequired();
            entity.Property(e => e.Disposition).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(e => e.Reason).HasMaxLength(1000).IsRequired();
            entity.Property(e => e.TrapFlagsCsv).HasMaxLength(256);
            entity.Property(e => e.GateDetail).HasMaxLength(128);
            entity.Property(e => e.OutcomeStatus).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.OutcomeCause).HasConversion<string>().HasMaxLength(32).IsRequired();
            // One row per name per run: a re-run of the same (date, horizon) replaces its own screen
            // verdict rather than stacking a second denominator underneath the same picks.
            entity.HasIndex(e => new { e.SignalRunId, e.Ticker }).IsUnique();
            entity.HasIndex(e => e.Ticker);
            entity.HasIndex(e => e.OutcomeStatus);
            entity.HasIndex(e => e.Disposition);
        });

        modelBuilder.Entity<PortfolioAccount>(entity =>
        {
            entity.ToTable("PortfolioAccounts");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.StartingCapitalPhp).HasDefaultValue(100_000m);
            entity.Property(e => e.CashBalancePhp).HasDefaultValue(100_000m);
            entity.Property(e => e.MaxRiskPerTradePct).HasDefaultValue(1.0m);
            entity.Property(e => e.SmallSizeRiskMultiplier).HasDefaultValue(0.5m);
            entity.Property(e => e.MaxPositionPct).HasDefaultValue(20.0m);
            entity.Property(e => e.MaxPortfolioHeatPct).HasDefaultValue(6.0m);
        });

        modelBuilder.Entity<PortfolioTrade>(entity =>
        {
            entity.ToTable("PortfolioTrades");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Ticker).HasMaxLength(16).IsRequired();
            entity.Property(e => e.CompanyName).HasMaxLength(160).IsRequired();
            entity.Property(e => e.Sector).HasMaxLength(80).IsRequired();
            entity.Property(e => e.Horizon).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.EdgeVerdict).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(1000).IsRequired();
            entity.HasIndex(e => e.Ticker);
            entity.HasIndex(e => e.Status);
        });

        modelBuilder.Entity<TrainedHorizonModel>(entity =>
        {
            entity.ToTable("TrainedHorizonModels");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Horizon).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.WeightsJson).IsRequired();
            entity.Property(e => e.FeatureStatsJson).IsRequired();
            entity.Property(e => e.LiveDrift).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.ValidationFoldCount).HasDefaultValue(1);
            entity.Property(e => e.ExpectedRWeightsJson).HasMaxLength(4000);
            entity.HasIndex(e => e.Horizon).IsUnique();
        });

        modelBuilder.Entity<StockFundamentalSnapshot>(entity =>
        {
            entity.ToTable("StockFundamentalSnapshots");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Ticker).HasMaxLength(16).IsRequired();
            entity.Property(e => e.ReportingCurrency).HasMaxLength(12).IsRequired();
            entity.Property(e => e.MarketCapPhp).HasPrecision(18, 2);
            entity.HasIndex(e => new { e.Ticker, e.AsOfDate }).IsUnique();
            entity.HasIndex(e => e.AsOfDate);
        });

        modelBuilder.Entity<InsiderTransaction>(entity =>
        {
            entity.ToTable("InsiderTransactions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Ticker).HasMaxLength(16).IsRequired();
            entity.Property(e => e.EdgeNo).HasMaxLength(64).IsRequired();
            entity.Property(e => e.InsiderName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.InsiderRole).HasMaxLength(120).IsRequired();
            entity.Property(e => e.SecurityType).HasMaxLength(64).IsRequired();
            entity.Property(e => e.Direction).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.OwnershipForm).HasMaxLength(16).IsRequired();
            entity.Property(e => e.TotalValuePhp).HasPrecision(18, 2);
            entity.HasIndex(e => new { e.EdgeNo, e.RowOrdinal }).IsUnique();
            entity.HasIndex(e => new { e.Ticker, e.AnnouncedDate });
        });

        modelBuilder.Entity<MacroCalendarEvent>(entity =>
        {
            entity.ToTable("MacroCalendarEvents");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Category).HasConversion<string>().HasMaxLength(24).IsRequired();
            entity.Property(e => e.Title).HasMaxLength(160).IsRequired();
            entity.Property(e => e.Impact).HasMaxLength(16).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(400).IsRequired();
            entity.Property(e => e.Source).HasMaxLength(16).IsRequired();
            entity.HasIndex(e => new { e.EventDate, e.Category, e.Title }).IsUnique();
            entity.HasIndex(e => e.EventDate);
        });

        modelBuilder.Entity<TickerResearchNote>(entity =>
        {
            entity.ToTable("TickerResearchNotes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Ticker).HasMaxLength(16).IsRequired();
            entity.Property(e => e.Category).HasConversion<string>().HasMaxLength(24).IsRequired();
            entity.Property(e => e.Conviction).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.Title).HasMaxLength(160).IsRequired();
            entity.Property(e => e.Body).HasMaxLength(4000).IsRequired();
            entity.Property(e => e.KpiSummary).HasMaxLength(240);
            entity.Property(e => e.SourceAttribution).HasMaxLength(160);
            entity.HasIndex(e => new { e.Ticker, e.AsOfDate });
            entity.HasIndex(e => e.AsOfDate);
        });

        modelBuilder.Entity<PromptEvalRun>(entity =>
        {
            entity.ToTable("PromptEvalRuns");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Horizon).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.Engine).HasMaxLength(128).IsRequired();
            entity.Property(e => e.Model).HasMaxLength(128).IsRequired();

            // Rates, R multiples and Brier scores stay well inside four decimal places; precision is
            // explicit because SQLite ignores it but a future PostgreSQL target will not.
            entity.Property(e => e.LlmFillRate).HasPrecision(9, 4);
            entity.Property(e => e.LlmWinRate).HasPrecision(9, 4);
            entity.Property(e => e.LlmMeanRealizedNetR).HasPrecision(9, 4);
            entity.Property(e => e.LlmProfitFactor).HasPrecision(9, 4);
            entity.Property(e => e.LlmBrierScore).HasPrecision(9, 4);
            entity.Property(e => e.LlmTop3WinRate).HasPrecision(9, 4);
            entity.Property(e => e.LlmTop3MeanRealizedNetR).HasPrecision(9, 4);
            entity.Property(e => e.QuantFillRate).HasPrecision(9, 4);
            entity.Property(e => e.QuantWinRate).HasPrecision(9, 4);
            entity.Property(e => e.QuantMeanRealizedNetR).HasPrecision(9, 4);
            entity.Property(e => e.QuantProfitFactor).HasPrecision(9, 4);
            entity.Property(e => e.QuantBrierScore).HasPrecision(9, 4);
            entity.Property(e => e.QuantTop3WinRate).HasPrecision(9, 4);
            entity.Property(e => e.QuantTop3MeanRealizedNetR).HasPrecision(9, 4);
            entity.Property(e => e.VetoFillRate).HasPrecision(9, 4);
            entity.Property(e => e.VetoWinRate).HasPrecision(9, 4);
            entity.Property(e => e.VetoMeanRealizedNetR).HasPrecision(9, 4);
            entity.Property(e => e.VetoProfitFactor).HasPrecision(9, 4);
            entity.Property(e => e.VetoBrierScore).HasPrecision(9, 4);
            entity.Property(e => e.VetoTop3WinRate).HasPrecision(9, 4);
            entity.Property(e => e.VetoTop3MeanRealizedNetR).HasPrecision(9, 4);
            entity.Property(e => e.VetoedWinRate).HasPrecision(9, 4);
            entity.Property(e => e.VetoedMeanRealizedNetR).HasPrecision(9, 4);
            entity.Property(e => e.VetoPrecisionPct).HasPrecision(9, 4);
            entity.Property(e => e.MeanSpearmanRho).HasPrecision(9, 4);
            entity.Property(e => e.DeltaWinRatePct).HasPrecision(9, 4);
            entity.Property(e => e.DeltaMeanRealizedNetR).HasPrecision(9, 4);
            entity.Property(e => e.DeltaBrierScore).HasPrecision(9, 4);

            entity.Property(e => e.ResultPayloadJson).IsRequired();

            // History is always read for one book, newest first: the index serves both halves.
            entity.HasIndex(e => new { e.Horizon, e.EvaluatedAtUtc });
        });
    }
}
