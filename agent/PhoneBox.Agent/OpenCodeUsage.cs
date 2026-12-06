using System.Diagnostics;
using System.Text.Json;

namespace PhoneBox.Agent;

public sealed record OpenCodeModelUsage(string Provider, string Model, long Tokens);
public sealed record OpenCodeMonthUsage(long StartsAt, long TotalTokens, IReadOnlyList<OpenCodeModelUsage> Models);

internal static class OpenCodeUsage
{
    internal static string DatabasePath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return Path.Combine(!string.IsNullOrWhiteSpace(data) && Path.IsPathFullyQualified(data)
            ? data : Path.Combine(home, ".local", "share"), "opencode", "opencode.db");
    }

    // Convert local midnight itself, rather than applying today's offset across a daylight-saving change.
    internal static long MonthStart(DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var midnight = new DateTime(local.Year, local.Month, 1);
        return new DateTimeOffset(midnight, zone.GetUtcOffset(midnight)).ToUnixTimeMilliseconds();
    }

    internal static async Task<OpenCodeMonthUsage?> ReadAsync(string sqlite, string database, DateTimeOffset now,
        CancellationToken ct, TimeZoneInfo? zone = null)
    {
        if (!File.Exists(database)) return null;
        var tables = await ReadRowsAsync<Table>(sqlite, database,
            "SELECT name FROM sqlite_schema WHERE type = 'table' AND name IN ('session_message', 'session', 'message');", ct);
        var v2 = tables.Any(t => t.Name == "session_message");
        var legacy = tables.Any(t => t.Name == "session") && tables.Any(t => t.Name == "message");
        if (!v2 && !legacy) return null;

        var monthStart = MonthStart(now, zone ?? TimeZoneInfo.Local);
        var timeFilter = FormattableString.Invariant($"m.time_created BETWEEN {monthStart} AND {now.ToUnixTimeMilliseconds()}");
        const string components = """
            coalesce(json_extract(m.data, '$.tokens.input'), 0) + coalesce(json_extract(m.data, '$.tokens.output'), 0)
            + coalesce(json_extract(m.data, '$.tokens.reasoning'), 0) + coalesce(json_extract(m.data, '$.tokens.cache.read'), 0)
            + coalesce(json_extract(m.data, '$.tokens.cache.write'), 0)
            """;
        var queries = new List<string>();
        if (v2)
            queries.Add($"""
                SELECT json_extract(m.data, '$.model.providerID'), json_extract(m.data, '$.model.id'), {components}
                FROM session_message m
                WHERE {timeFilter} AND m.type = 'assistant' AND json_type(m.data, '$.tokens') = 'object'
                """);
        if (legacy)
        {
            // Migration preserves message IDs and timestamps. Prefer the V2 row when it has usable token data.
            var excludeMigrated = v2 ? """
                AND NOT EXISTS (SELECT 1 FROM session_message v WHERE v.id = m.id AND v.type = 'assistant'
                    AND json_type(v.data, '$.tokens') = 'object')
                """ : "";
            queries.Add(FormattableString.Invariant($"""
                SELECT json_extract(m.data, '$.providerID'), json_extract(m.data, '$.modelID'),
                    coalesce(json_extract(m.data, '$.tokens.total'), {components})
                FROM session s CROSS JOIN message m ON m.session_id = s.id
                WHERE s.time_updated >= {monthStart} AND {timeFilter}
                    AND json_extract(m.data, '$.role') = 'assistant' AND json_type(m.data, '$.tokens') = 'object'
                    {excludeMigrated}
                """));
        }

        var models = await ReadRowsAsync<OpenCodeModelUsage>(sqlite, database, $"""
            WITH messages(provider, model, tokens) AS ({string.Join(" UNION ALL ", queries)})
            SELECT coalesce(provider, '') AS provider, coalesce(model, '') AS model, sum(tokens) AS tokens
            FROM messages GROUP BY coalesce(provider, ''), coalesce(model, '') ORDER BY tokens DESC, provider, model;
            """, ct);
        return new OpenCodeMonthUsage(monthStart, models.Sum(m => m.Tokens), models);
    }

    private sealed record Table(string Name);

    private static async Task<T[]> ReadRowsAsync<T>(string sqlite, string database, string sql, CancellationToken ct)
    {
        var start = new ProcessStartInfo(sqlite);
        foreach (var arg in new[] { "-init", OperatingSystem.IsWindows() ? "NUL" : "/dev/null", "-batch", "-bail",
                     "-readonly", "-json", "-cmd", ".timeout 1000", database })
            start.ArgumentList.Add(arg);
        var result = await ToolProcess.RunAsync(start, TimeSpan.FromSeconds(5), ct, "PRAGMA query_only = ON;\n" + sql);
        if (result.ExitCode != 0) throw new IOException("OpenCode SQLite query failed");
        return string.IsNullOrWhiteSpace(result.Output) ? []
            : JsonSerializer.Deserialize<T[]>(result.Output, JsonSerializerOptions.Web) ?? [];
    }
}
