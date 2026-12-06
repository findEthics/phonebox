using System.Diagnostics;
using Xunit;

namespace PhoneBox.Agent.Tests;

public sealed class OpenCodeUsageTests
{
    [Fact]
    public async Task MonthToDateUsesLocalMidnightAndCountsMigratedMessagesOnlyOnce()
    {
        var sqlite = ToolProcess.Find("sqlite3");
        if (sqlite is null) return;
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var db = Path.Combine(dir.FullName, "opencode.db");
            var start = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.FromHours(5.5));
            var now = start.AddDays(2);
            var zone = TimeZoneInfo.CreateCustomTimeZone("Test UTC+05:30", start.Offset, "Test", "Test");
            var boundary = start.ToUnixTimeMilliseconds();
            var seed = new ProcessStartInfo(sqlite);
            seed.ArgumentList.Add(db);
            var result = await ToolProcess.RunAsync(seed, TimeSpan.FromSeconds(5), CancellationToken.None, $$$"""
                CREATE TABLE session(id TEXT PRIMARY KEY, time_updated INTEGER);
                CREATE TABLE message(id TEXT PRIMARY KEY, session_id TEXT, time_created INTEGER, data TEXT);
                CREATE TABLE session_message(id TEXT PRIMARY KEY, type TEXT, time_created INTEGER, data TEXT);
                INSERT INTO session VALUES ('legacy', {{{boundary + 2}}});
                INSERT INTO message VALUES
                  ('old', 'legacy', {{{boundary - 1}}}, '{"role":"assistant","providerID":"first","modelID":"shared","tokens":{"total":99}}'),
                  ('migrated', 'legacy', {{{boundary}}}, '{"role":"assistant","providerID":"first","modelID":"shared","tokens":{"total":99}}'),
                  ('legacy-only', 'legacy', {{{boundary + 1}}}, '{"role":"assistant","providerID":"second","modelID":"shared","tokens":{"total":7,"input":2}}');
                INSERT INTO session_message VALUES
                  ('migrated', 'assistant', {{{boundary}}}, '{"model":{"providerID":"first","id":"shared"},"tokens":{"input":2,"output":3,"reasoning":4,"cache":{"read":5,"write":6} } }'),
                  ('future', 'assistant', {{{now.ToUnixTimeMilliseconds() + 1}}}, '{"model":{"providerID":"first","id":"shared"},"tokens":{"input":99}}');
                """);
            Assert.Equal(0, result.ExitCode);

            var usage = await OpenCodeUsage.ReadAsync(sqlite, db, now, CancellationToken.None, zone);

            Assert.NotNull(usage);
            Assert.Equal(boundary, usage.StartsAt);
            Assert.Equal(27, usage.TotalTokens);
            Assert.Equal(new[] { new OpenCodeModelUsage("first", "shared", 20), new("second", "shared", 7) }, usage.Models);
            var nextMonth = await OpenCodeUsage.ReadAsync(sqlite, db, now.AddMonths(1), CancellationToken.None, zone);
            Assert.NotNull(nextMonth);
            Assert.Empty(nextMonth.Models);
        }
        finally { dir.Delete(recursive: true); }
    }
}
