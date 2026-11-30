using System.Net;
using UsageWidget;

internal static class OpenAiCostChecks
{
    internal static async Task RunAsync(Action<bool, string> check)
    {
        const string firstPage = """
            {"data":[{"results":[{"amount":{"value":1.23,"currency":"usd"}}]}],"has_more":true,"next_page":"second+page"}
            """;
        const string lastPage = """
            {"data":[{"results":[{"amount":{"value":2.19,"currency":"usd"}}]}],"has_more":false,"next_page":null}
            """;
        const string limit = """
            {"threshold_amount":2000,"currency":"USD","interval":"month"}
            """;
        var now = new DateTimeOffset(2026, 12, 1, 5, 0, 0, TimeSpan.FromHours(9));
        using var handler = new FixtureHandler();
        using var http = new HttpClient(handler);
        var costs = new OpenAiCosts(http);

        handler.Responses.Enqueue((HttpStatusCode.OK, firstPage));
        handler.Responses.Enqueue((HttpStatusCode.OK, lastPage));
        handler.Responses.Enqueue((HttpStatusCode.OK, limit));
        check(await costs.ReadAsync("fixture-admin-key", now, default) == new OpenAiCostSnapshot("ready", 3.42m, 20m),
            "API costs sum all pages in USD and convert the monthly threshold from cents");
        var start = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        check(handler.Requests[0].Contains($"start_time={start}&end_time={now.ToUnixTimeSeconds()}") &&
            handler.Requests[1].EndsWith("page=second%2Bpage", StringComparison.Ordinal) &&
            handler.Requests[2] == "https://api.openai.com/v1/organization/spend_limit",
            "API cost and limit requests use the same organization scope and UTC calendar month");

        foreach (var status in new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound, HttpStatusCode.ServiceUnavailable })
        {
            handler.Responses.Enqueue((HttpStatusCode.OK, lastPage));
            handler.Responses.Enqueue((status, ""));
            check(await costs.ReadAsync("fixture-admin-key", now, default) == new OpenAiCostSnapshot("ready", 2.19m),
                $"API costs stay visible when the limit responds with {(int)status}");
        }

        handler.Responses.Enqueue((HttpStatusCode.OK, """{"data":[],"has_more":false}"""));
        handler.Responses.Enqueue((HttpStatusCode.OK, """{"threshold_amount":"unknown"}"""));
        check(await costs.ReadAsync("fixture-admin-key", now, default) == new OpenAiCostSnapshot("ready", 0),
            "An empty cost report is zero and malformed limit data is ignored");

        handler.Responses.Enqueue((HttpStatusCode.Unauthorized, ""));
        check(await costs.ReadAsync("fixture-admin-key", now, default) == new OpenAiCostSnapshot("permissionRequired"),
            "Denied API costs show the permission state without requesting the limit");

        handler.Responses.Enqueue((HttpStatusCode.OK, firstPage));
        handler.Responses.Enqueue((HttpStatusCode.OK, firstPage));
        check(await costs.ReadAsync("fixture-admin-key", now, default) == new OpenAiCostSnapshot("unavailable"),
            "A failed paginated report does not display a partial cost");
    }

    private sealed class FixtureHandler : HttpMessageHandler
    {
        internal Queue<(HttpStatusCode Status, string Body)> Responses { get; } = new();
        internal List<string> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Get || request.Headers.Authorization?.ToString() != "Bearer fixture-admin-key")
                throw new InvalidOperationException("The request must be a read-only call with the fixture credential.");
            Requests.Add(request.RequestUri!.AbsoluteUri);
            var (status, body) = Responses.Dequeue();
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
