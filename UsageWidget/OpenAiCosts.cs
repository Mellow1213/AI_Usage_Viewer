using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace UsageWidget;

internal sealed record OpenAiCostSnapshot(string Status, decimal? Spent = null, decimal? Limit = null);

internal sealed class OpenAiCosts(HttpClient http)
{
    private const string Api = "https://api.openai.com/v1/organization/";

    internal static DateTimeOffset MonthStart(DateTimeOffset now) =>
        new(now.UtcDateTime.Year, now.UtcDateTime.Month, 1, 0, 0, 0, TimeSpan.Zero);

    internal async Task<OpenAiCostSnapshot> ReadAsync(string key, DateTimeOffset now, CancellationToken cancellation)
    {
        decimal spent;
        try
        {
            spent = await ReadSpendAsync(key, now, cancellation);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return new("permissionRequired");
        }
        catch (Exception ex) when (!cancellation.IsCancellationRequested && IsReadFailure(ex))
        {
            return new("unavailable");
        }

        try
        {
            using var response = await GetAsync("spend_limit", key, cancellation);
            if (response.IsSuccessStatusCode)
            {
                using var json = await ReadJsonAsync(response, cancellation);
                var limit = json.RootElement;
                if (limit.GetProperty("interval").GetString() == "month" &&
                    string.Equals(limit.GetProperty("currency").GetString(), "usd", StringComparison.OrdinalIgnoreCase) &&
                    limit.GetProperty("threshold_amount").TryGetInt64(out var cents) && cents >= 0)
                    return new("ready", spent, cents / 100m);
            }
        }
        catch (Exception ex) when (!cancellation.IsCancellationRequested && IsReadFailure(ex))
        {
            // Costs are independently useful when the limit endpoint is unavailable.
        }
        return new("ready", spent);
    }

    private async Task<decimal> ReadSpendAsync(string key, DateTimeOffset now, CancellationToken cancellation)
    {
        var start = MonthStart(now).ToUnixTimeSeconds();
        var end = Math.Max(start + 1, now.ToUnixTimeSeconds());
        var query = FormattableString.Invariant($"costs?start_time={start}&end_time={end}&bucket_width=1d&limit=31");
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        var url = query;
        decimal spent = 0;
        while (true)
        {
            using var response = await GetAsync(url, key, cancellation);
            response.EnsureSuccessStatusCode();
            using var json = await ReadJsonAsync(response, cancellation);
            var page = json.RootElement;
            foreach (var bucket in page.GetProperty("data").EnumerateArray())
            foreach (var item in bucket.GetProperty("results").EnumerateArray())
            {
                var amount = item.GetProperty("amount");
                if (!string.Equals(amount.GetProperty("currency").GetString(), "usd", StringComparison.OrdinalIgnoreCase))
                    throw new JsonException("OpenAI costs returned a currency other than USD.");
                spent += amount.GetProperty("value").GetDecimal();
            }
            if (!page.GetProperty("has_more").GetBoolean()) return spent;
            var cursor = page.GetProperty("next_page").GetString();
            if (string.IsNullOrEmpty(cursor) || !cursors.Add(cursor))
                throw new JsonException("OpenAI costs returned an invalid pagination cursor.");
            url = query + "&page=" + Uri.EscapeDataString(cursor);
        }
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string key, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return await http.SendAsync(request, cancellation);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        using var stream = await response.Content.ReadAsStreamAsync(cancellation);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellation);
    }

    private static bool IsReadFailure(Exception ex) =>
        ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException
            or KeyNotFoundException or FormatException or OverflowException;
}
