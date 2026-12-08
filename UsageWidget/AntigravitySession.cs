using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace UsageWidget;

internal sealed class AntigravitySession : IAccountSession
{
    internal const string Id = "antigravity";
    internal const string SetupMessage = "Antigravity CLI 1.5.22 이상에서 Google 계정으로 로그인해주세요.";
    private readonly bool _testMode;
    private readonly Func<ProcessStartInfo> _startInfo;
    private ProviderUsage _observed = new(Id, "disconnected", SetupMessage, []);
    private DateTimeOffset _lastAttempt;

    public AiAccountProfile Profile { get; set; }
    public AccountConnection Account { get; set; } = new(Id, "system", "disconnected");
    public ProviderUsage Usage { get; set; } = new(Id, "disconnected", SetupMessage, []);

    internal AntigravitySession(AiAccountProfile profile, bool testMode = false, Func<ProcessStartInfo>? startInfo = null)
    {
        Profile = profile;
        _testMode = testMode;
        _startInfo = startInfo ?? (() => new ProcessStartInfo(FindExecutable()));
    }

    public async Task<AccountConnection> ReadAccountAsync(CancellationToken token, bool force = false)
    {
        if (!_testMode && (force || DateTimeOffset.UtcNow - _lastAttempt >= TimeSpan.FromMinutes(5)))
        {
            _observed = await ReadCliUsageAsync(token);
            _lastAttempt = DateTimeOffset.UtcNow;
        }

        // `agy usage` also establishes whether a login can be used. It does not return an account ID.
        return _observed.Status is "ready" or "unavailable"
            ? new(Id, "system", "connected")
            : new(Id, "system", _observed.Status, Message: _observed.Message);
    }

    public Task<ProviderUsage> ReadUsageAsync(bool force, bool skipQueries, CancellationToken token) => Task.FromResult(_observed);

    private async Task<ProviderUsage> ReadCliUsageAsync(CancellationToken token)
    {
        try
        {
            var info = _startInfo();
            info.ArgumentList.Add("usage");
            info.ArgumentList.Add("--json");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardInput = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            // The card follows the CLI's Google login, independent of API billing environment variables.
            info.Environment.Remove("GEMINI_API_KEY");
            info.Environment.Remove("AGY_ADC_AUTH");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var process = Process.Start(info) ?? throw new IOException("Antigravity CLI did not start.");
            try
            {
                process.StandardInput.Close();
                var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
                await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(timeout.Token));
                if (process.ExitCode == 0) return ParseUsage(await stdout);
                var diagnostics = await stderr + "\n" + await stdout;
                if (diagnostics.Contains("please sign in", StringComparison.OrdinalIgnoreCase)
                    || diagnostics.Contains("please log back in", StringComparison.OrdinalIgnoreCase))
                    return new(Id, "disconnected", SetupMessage, []);
                if (diagnostics.Contains("unexpected argument", StringComparison.OrdinalIgnoreCase)
                    || diagnostics.Contains("unknown command", StringComparison.OrdinalIgnoreCase))
                    return new(Id, "error", "Antigravity CLI를 1.5.22 이상으로 업데이트해주세요.", []);
                throw new IOException("Antigravity usage command failed.");
            }
            finally
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                { WidgetStorage.Log("Antigravity reader cleanup failed", ex); }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (FileNotFoundException) { return new(Id, "error", SetupMessage, []); }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or OperationCanceledException or JsonException)
        {
            WidgetStorage.Log("Antigravity usage read failed", ex);
            return new(Id, "error", "조회 실패 · Antigravity CLI 로그인과 네트워크를 확인해주세요.", []);
        }
    }

    internal static ProviderUsage ParseUsage(string output)
    {
        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;
        var status = ReadField(root, "status");
        if (status.ValueKind != JsonValueKind.String || status.GetString() != "SUCCESS")
            throw new JsonException("Antigravity did not report a successful usage query.");
        var command = ReadField(root, "command");
        var groups = ReadField(ReadField(command, "data"), "groups");
        if (groups.ValueKind != JsonValueKind.Array) throw new JsonException("Antigravity quota groups are missing.");

        var windows = new Dictionary<string, QuotaWindow>();
        foreach (var group in groups.EnumerateArray())
        {
            var buckets = ReadField(group, "buckets");
            if (buckets.ValueKind != JsonValueKind.Array) continue;
            foreach (var bucket in buckets.EnumerateArray())
            {
                var id = ReadField(bucket, "id");
                var key = id.ValueKind == JsonValueKind.String ? id.GetString() : null;
                if (key is not ("gemini-5h" or "gemini-weekly")) continue;
                var fraction = ReadField(bucket, "remaining_fraction");
                if (fraction.ValueKind != JsonValueKind.Number || !fraction.TryGetDouble(out var remaining)
                    || !double.IsFinite(remaining) || remaining is < 0 or > 1) continue;

                var reset = ReadField(bucket, "reset_time");
                long? resetsAt = reset.ValueKind == JsonValueKind.String && reset.TryGetDateTimeOffset(out var time)
                    && time > DateTimeOffset.UnixEpoch ? time.ToUnixTimeSeconds() : null;
                windows.TryAdd(key, new(key, key == "gemini-5h" ? "5시간" : "주간", 100 - remaining * 100, resetsAt));
            }
        }

        return windows.Count > 0 ? new(Id, "ready", "Antigravity에서 조회한 Gemini 사용량", windows.Values.ToArray(), DateTimeOffset.UtcNow)
            : new(Id, "unavailable", "이 계정에서 표시할 Gemini 한도를 찾지 못했습니다.", []);
    }

    private static JsonElement ReadField(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    private static string FindExecutable()
    {
        var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "bin", "agy.exe");
        if (File.Exists(installed)) return installed;
        foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var directory = entry.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(directory)) continue;
            var executable = Path.Combine(directory, "agy.exe");
            if (File.Exists(executable)) return executable;
        }
        throw new FileNotFoundException("Antigravity CLI is not installed.");
    }

    public void RestartClient() { _lastAttempt = default; _observed = new(Id, "disconnected", SetupMessage, []); }
    public void ReleaseIdleResources() { }
    public void PrepareSourceChange() { }
    public Task LoginAsync(Action<string> openLogin, CancellationToken token) => throw new NotSupportedException("Sign in through Antigravity CLI.");
    public Task CancelLoginAsync(CancellationToken token) => Task.CompletedTask;
    public Task LogoutAsync(CancellationToken token) => Task.CompletedTask;
    public void Dispose() { }
}
