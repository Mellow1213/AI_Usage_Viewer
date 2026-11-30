using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace UsageWidget;

public partial class MainWindow
{
    private static readonly HttpClient OpenAiCostHttp = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15)
    };
    private readonly OpenAiCosts _openAiCosts = new(OpenAiCostHttp);
    private OpenAiCostSnapshot _openAiCost = new("permissionRequired");
    private string? _openAiAdminKey;
    private bool _openAiKeyDialogOpen;
    private CancellationTokenSource? _openAiCostRequest;
    private DateTimeOffset _lastOpenAiCostAttempt;
    private string OpenAiCostKeyPath => Path.Combine(_dataDirectory, "openai-admin-key.json");

    private object? OpenAiCostState => _testMode ? null : new
    {
        _openAiCost.Status,
        _openAiCost.Spent,
        _openAiCost.Limit,
        HasKey = _openAiAdminKey is not null,
        Refreshing = _openAiCostRequest is not null
    };

    private string? ReadOpenAiAdminKey()
    {
        try
        {
            if (!File.Exists(OpenAiCostKeyPath)) return null;
            var encrypted = JsonSerializer.Deserialize<byte[]>(File.ReadAllText(OpenAiCostKeyPath), WidgetStorage.Json);
            if (encrypted is null) return null;
            var decoded = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(decoded); }
            finally { CryptographicOperations.ZeroMemory(decoded); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException)
        {
            WidgetStorage.Log("OpenAI API key could not be loaded", ex);
            return null;
        }
    }

    private async Task ConfigureOpenAiCostsAsync()
    {
        if (_testMode || _openAiKeyDialogOpen) return;
        var dialog = new OpenAiCostKeyDialog(_openAiAdminKey is not null) { Owner = this };
        _openAiKeyDialogOpen = true;
        try
        {
            if (dialog.ShowDialog() != true || _closed) return;
            if (dialog.Key is null)
            {
                File.Delete(OpenAiCostKeyPath);
            }
            else
            {
                var keyBytes = Encoding.UTF8.GetBytes(dialog.Key);
                try
                {
                    var encrypted = ProtectedData.Protect(keyBytes, null, DataProtectionScope.CurrentUser);
                    WidgetStorage.Write(OpenAiCostKeyPath, encrypted);
                }
                finally { CryptographicOperations.ZeroMemory(keyBytes); }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            WidgetStorage.Log("OpenAI API key could not be saved", ex);
            MessageBox.Show(this, "OpenAI API 조회 키를 저장하거나 삭제하지 못했습니다.", "OpenAI API 비용",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        finally { _openAiKeyDialogOpen = false; }

        _openAiCostRequest?.Cancel();
        _openAiCostRequest = null;
        _openAiAdminKey = dialog.Key;
        _openAiCost = new("permissionRequired");
        if (_openAiAdminKey is null) Publish();
        else await RefreshOpenAiCostsAsync();
    }

    private async Task RefreshOpenAiCostsAsync(bool automatic = false)
    {
        if (_closed || _openAiKeyDialogOpen || _openAiCostRequest is not null || _openAiAdminKey is not { } key) return;
        var now = DateTimeOffset.UtcNow;
        var newMonth = OpenAiCosts.MonthStart(now) != OpenAiCosts.MonthStart(_lastOpenAiCostAttempt);
        if (automatic && !newMonth && now - _lastOpenAiCostAttempt < TimeSpan.FromMinutes(5)) return;

        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _openAiCostRequest = request;
        _lastOpenAiCostAttempt = now;
        if (newMonth || _openAiCost.Status != "ready") _openAiCost = new("loading");
        Publish();
        try
        {
            var result = await _openAiCosts.ReadAsync(key, now, request.Token);
            if (!request.IsCancellationRequested) _openAiCost = result;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_openAiCostRequest, request))
            {
                _openAiCostRequest = null;
                if (!_closed) Publish();
            }
        }
    }

    private async Task RefreshAllUsageAsync() =>
        await Task.WhenAll(RefreshOpenAiCostsAsync(), RefreshAsync(true));

    private void OpenOpenAiCostLink(bool billing)
    {
        if (_testMode) return;
        var url = billing ? "https://platform.openai.com/settings/organization/billing"
            : "https://platform.openai.com/settings/organization/usage";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Win32Exception ex) { WidgetStorage.Log("OpenAI platform page could not be opened", ex); }
    }
}
