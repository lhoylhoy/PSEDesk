using System.Globalization;
using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PseSignalDesk.Infrastructure.AI;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;
using PseSignalDesk.Infrastructure.Knowledge;
using PseSignalDesk.Infrastructure.MarketData;
using PseSignalDesk.Infrastructure.Persistence;
using PseSignalDesk.Infrastructure.Scheduling;
using PseSignalDesk.WebApi.Middleware;
using PseSignalDesk.WebApi.Services;
using PseSignalDesk.Application.AI;
using PseSignalDesk.Application.Analytics;
using PseSignalDesk.Application.Knowledge;
using PseSignalDesk.Application.MarketData;
using PseSignalDesk.Application.Outcomes;
using PseSignalDesk.Application.Portfolio;
using PseSignalDesk.Application.Research;
using PseSignalDesk.Application.Signals;

namespace PseSignalDesk.WebApi.Startup;

/// <summary>
/// Where the desk's SQLite book lives and what it may be read by. The path resolution and the
/// owner-only permission hardening are one concern, so both callers share this type.
/// </summary>
internal static class DatabaseConnection
{
    // Narrows the SQLite database (and any existing -wal/-shm sidecar) to owner-only access. SQLite
    // creates the file with the process umask — 0644 on a default macOS/Linux login — which would let
    // any other account on a shared machine read the blotter, the research vault and the knowledge
    // base. The file is opened (creating it empty when it does not exist yet) and the mode set before
    // the first migration, so SQLite never gets to write a world-readable file; SQLite copies the main
    // file's permissions onto a sidecar it creates later. Windows inherits the per-user profile ACL,
    // and an in-memory or unwritable path is not worth failing the boot over: a warning names the file
    // and the OS default stands.
    internal static void HardenDatabaseFilePermissions(string connectionString, ILogger logger)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var dataSource = new SqliteConnectionStringBuilder(connectionString).DataSource;

        if (string.IsNullOrWhiteSpace(dataSource) ||
            dataSource.Equals(":memory:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            var path = Path.GetFullPath(dataSource);
            var directory = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // OpenOrCreate so an existing book keeps its contents: only the mode changes.
            using (File.Open(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
            }

            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

            foreach (var sidecar in new[] { path + "-wal", path + "-shm" })
            {
                if (File.Exists(sidecar))
                {
                    File.SetUnixFileMode(sidecar, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            logger.LogWarning(
                ex,
                "Could not restrict {Path} to the current account; it keeps the operating system's default permissions.",
                dataSource);
        }
    }

    internal static string ResolveConnectionString(string? configured, string contentRootPath)
    {
        var value = string.IsNullOrWhiteSpace(configured) ? "Data Source=pse_signals.db" : configured;
        var connectionBuilder = new SqliteConnectionStringBuilder(value);

        if (string.IsNullOrWhiteSpace(connectionBuilder.DataSource) ||
            connectionBuilder.DataSource.Equals(":memory:", StringComparison.OrdinalIgnoreCase) ||
            Path.IsPathRooted(connectionBuilder.DataSource))
        {
            return value;
        }

        connectionBuilder.DataSource = Path.Combine(contentRootPath, connectionBuilder.DataSource);
        return connectionBuilder.ToString();
    }
}
