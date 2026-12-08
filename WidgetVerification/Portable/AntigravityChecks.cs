using System.Diagnostics;
using System.Reflection;
using UsageWidget;

internal static class AntigravityChecks
{
    private const string QuotaFixture = """
        {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[
          {"name":"Gemini Models","buckets":[
            {"id":"gemini-weekly","remaining_fraction":0.6875,"reset_time":"2035-12-08T06:54:52Z"},
            {"id":"gemini-5h","remaining_fraction":1,"reset_time":"1970-01-01T00:00:00Z"}]},
          {"name":"Claude and GPT models","buckets":[{"id":"3p-weekly","remaining_fraction":0.1}]}
        ]}}}
        """;

    internal static async Task RunAsync(string directory, Action<bool, string> check)
    {
        var legacy = new ConnectionPreferences(true, true, true, true);
        var profiles = AiAccountPreferences.Read(directory, legacy);
        var profile = profiles.Profiles.Single(p => p.Id == AntigravitySession.Id);
        check(!profile.Enabled && !profile.UseSystem && !DashboardPreferences.Read(directory, legacy).ProviderIds.Contains(profile.Id),
            "Gemini remains opt-in when migrating connected Codex and Claude accounts");
        check(AiServices.ServiceOf("antigravity-" + Guid.NewGuid().ToString("N")) is null,
            "Gemini has a single system CLI slot");
        var connectedProfile = profile with { Enabled = true, UseSystem = true, Nickname = "CLI" };
        profiles.Update(connectedProfile).Save(directory);
        check(AiAccountPreferences.Read(directory, legacy).Profiles.Contains(connectedProfile), "Gemini connection preferences survive restart");
        profiles.Update(connectedProfile).Remove(profile.Id).Save(directory);
        check(AiAccountPreferences.Read(directory, legacy).Profiles.Single(p => p.Id == profile.Id) == profile,
            "Removing Gemini clears its widget connection and alias");

        var outcome = "ready";
        var reads = 0;
        using var session = new AntigravitySession(connectedProfile, startInfo: () =>
        {
            reads++;
            var start = new ProcessStartInfo(Environment.ProcessPath!);
            if (Path.GetFileNameWithoutExtension(start.FileName) == "dotnet") start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            start.ArgumentList.Add("antigravity-fixture");
            start.ArgumentList.Add(outcome);
            start.Environment["GEMINI_API_KEY"] = "fixture";
            start.Environment["AGY_ADC_AUTH"] = "fixture";
            return start;
        });
        var account = await session.ReadAccountAsync(default);
        var usage = await session.ReadUsageAsync(false, false, default);
        check(account is { Status: "connected", Source: "system", Email: null } && usage.Windows.Count == 2,
            "Official usage command connects the CLI slot and returns only Gemini limits");
        var weekly = usage.Windows.Single(w => w.Key == "gemini-weekly");
        var fiveHour = usage.Windows.Single(w => w.Key == "gemini-5h");
        check(weekly.RemainingPercent == 68.75 && weekly.ResetsAt == new DateTimeOffset(2035, 12, 8, 6, 54, 52, TimeSpan.Zero).ToUnixTimeSeconds()
            && fiveHour.RemainingPercent == 100 && fiveHour.ResetsAt is null,
            "Gemini preserves fractional percentages, UTC resets and unstarted windows");
        outcome = "signed-out";
        check((await session.ReadAccountAsync(default)).Status == "connected" && reads == 1, "Background refresh reuses the recent Gemini observation");
        check((await session.ReadAccountAsync(default, force: true)).Status == "disconnected"
            && (await session.ReadUsageAsync(false, false, default)).Windows.Count == 0 && reads == 2,
            "Manual refresh detects a signed-out CLI and drops its previous quotas");

        outcome = "old-cli";
        account = await session.ReadAccountAsync(default, force: true);
        check(account.Status == "error" && account.Message?.Contains("1.5.22") == true, "Older CLI reports the required update");
        outcome = "no-limits";
        check((await session.ReadAccountAsync(default, force: true)).Status == "connected"
            && (await session.ReadUsageAsync(false, false, default)).Status == "unavailable", "Gemini with no reported limits does not display a fabricated percentage");
        outcome = "network";
        check((await session.ReadAccountAsync(default, force: true)).Status == "error", "Gemini distinguishes network failure from sign-out");
    }

    internal static async Task RunFixtureAsync(string[] args)
    {
        if (args is not [var outcome, "usage", "--json"] || Environment.GetEnvironmentVariable("GEMINI_API_KEY") is not null
            || Environment.GetEnvironmentVariable("AGY_ADC_AUTH") is not null)
        {
            Environment.ExitCode = 2;
            return;
        }
        (string? Output, string? Error) result = outcome switch
        {
            "ready" => (QuotaFixture, null),
            "no-limits" => ("""{"status":"SUCCESS","command":{"data":{"groups":[]}}}""", null),
            "signed-out" => (null, "Error: Please sign in to view account usage."),
            "old-cli" => (null, "Error: unexpected argument \"usage\"."),
            _ => (null, "Error: network unreachable")
        };
        if (result.Error is not null) { Environment.ExitCode = 1; await Console.Error.WriteLineAsync(result.Error); }
        else await Console.Out.WriteLineAsync(result.Output);
    }
}
