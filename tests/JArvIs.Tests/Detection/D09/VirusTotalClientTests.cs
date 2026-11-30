using System.Net;
using JArvIs.Detection.D09;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D09;

public sealed class VirusTotalClientTests
{
    private const string TestApiKey = "SECRET_TEST_VT_KEY_999999";

    private static string BuildStatsJson(int malicious, int suspicious, int harmless, int undetected) => $$"""
        {
          "data": {
            "attributes": {
              "last_analysis_stats": {
                "malicious": {{malicious}},
                "suspicious": {{suspicious}},
                "harmless": {{harmless}},
                "undetected": {{undetected}}
              }
            }
          }
        }
        """;

    private static VirusTotalClient CreateClient(
        FakeHttpHandler handler,
        string? apiKey = TestApiKey,
        RateLimiter? limiter = null,
        CapturingLogger<VirusTotalClient>? logger = null,
        TimeProvider? timeProvider = null,
        bool enabled = true)
    {
        var http = new HttpClient(handler);
        var rateLimiter = limiter ?? new RateLimiter(10, 500, timeProvider);
        return new VirusTotalClient(
            http,
            rateLimiter,
            (Microsoft.Extensions.Logging.ILogger<VirusTotalClient>?)logger ?? NullLogger<VirusTotalClient>.Instance,
            () => apiKey,
            enabled,
            timeProvider);
    }

    [Theory]
    [InlineData(0, 0, 20, 15, IntelVerdict.Clean)]      // 0 malveillant, >= 30 moteurs non malveillants
    [InlineData(0, 0, 0, 30, IntelVerdict.Clean)]       // 30 undetected -> Clean
    [InlineData(0, 0, 10, 10, IntelVerdict.Unknown)]    // < 30 moteurs -> pas Clean
    [InlineData(2, 0, 20, 40, IntelVerdict.Suspicious)] // 2 malveillants -> Suspicious
    [InlineData(0, 2, 20, 40, IntelVerdict.Suspicious)] // 2 suspects -> Suspicious
    [InlineData(12, 1, 10, 30, IntelVerdict.Bad)]       // 12 malveillants (>= 5) -> Bad
    public async Task LookupHashAsync_ParsesStatsAndClassifiesVerdict(
        int malicious, int suspicious, int harmless, int undetected, IntelVerdict expectedVerdict)
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(malicious, suspicious, harmless, undetected));
        var client = CreateClient(handler);

        var result = await client.LookupHashAsync("abc123", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(expectedVerdict, result!.Verdict);
        Assert.Equal(malicious, result.MaliciousCount);
        Assert.Equal(suspicious, result.SuspiciousCount);
        var req = Assert.Single(handler.Requests);
        Assert.Equal("https://www.virustotal.com/api/v3/files/abc123", req.RequestUri!.ToString());
        Assert.True(req.Headers.TryGetValues("x-apikey", out var headerValues));
        Assert.Equal(TestApiKey, Assert.Single(headerValues));
    }

    [Theory]
    [InlineData(3, IntelVerdict.Bad)]        // IP : >= 3 malveillants -> Bad
    [InlineData(2, IntelVerdict.Suspicious)] // IP : 1 à 2 -> Suspicious
    [InlineData(0, IntelVerdict.Clean)]      // 0 malveillant et >= 30 moteurs -> Clean
    public async Task LookupIpAsync_AppliesIpThreshold(int malicious, IntelVerdict expected)
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(malicious, 0, 30, 10));
        var client = CreateClient(handler);

        var result = await client.LookupIpAsync("8.8.8.8", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(expected, result!.Verdict);
        var req = Assert.Single(handler.Requests);
        Assert.Equal("https://www.virustotal.com/api/v3/ip_addresses/8.8.8.8", req.RequestUri!.ToString());
    }

    [Fact]
    public async Task LookupHashAsync_ReturnsUnknown_OnHttp404()
    {
        var handler = FakeHttpHandler.WithStatus(HttpStatusCode.NotFound);
        var client = CreateClient(handler);

        var result = await client.LookupHashAsync("deadbeef", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(IntelVerdict.Unknown, result!.Verdict);
    }

    [Fact]
    public async Task LookupHashAsync_ReturnsNullWithoutException_On429_NetworkError_Timeout_AndInvalidJson()
    {
        var time = new FakeTimeProvider();
        var logger = new CapturingLogger<VirusTotalClient>();

        // 429
        var client429 = CreateClient(FakeHttpHandler.WithStatus(HttpStatusCode.TooManyRequests), logger: logger, timeProvider: time);
        Assert.Null(await client429.LookupHashAsync("h1", CancellationToken.None));

        // Erreur réseau
        var netHandler = new FakeHttpHandler((_, _) => throw new HttpRequestException("Connexion refusée"));
        var clientNet = CreateClient(netHandler, logger: logger, timeProvider: time);
        Assert.Null(await clientNet.LookupHashAsync("h2", CancellationToken.None));

        // Délai dépassé (TaskCanceledException interne sans annulation de ct)
        var timeoutHandler = new FakeHttpHandler((_, _) => throw new TaskCanceledException("Délai dépassé"));
        var clientTimeout = CreateClient(timeoutHandler, logger: logger, timeProvider: time);
        Assert.Null(await clientTimeout.LookupHashAsync("h3", CancellationToken.None));

        // JSON invalide
        var invalidJsonClient = CreateClient(FakeHttpHandler.WithJson("{ invalide "), logger: logger, timeProvider: time);
        Assert.Null(await invalidJsonClient.LookupHashAsync("h4", CancellationToken.None));
    }

    [Fact]
    public async Task ErrorLogging_IsThrottledToOneLinePerTenMinutes()
    {
        var time = new FakeTimeProvider();
        var logger = new CapturingLogger<VirusTotalClient>();
        var client = CreateClient(
            FakeHttpHandler.WithStatus(HttpStatusCode.TooManyRequests),
            limiter: new RateLimiter(100, 500, time),
            logger: logger,
            timeProvider: time);

        await client.LookupHashAsync("h1", CancellationToken.None);
        await client.LookupHashAsync("h2", CancellationToken.None);
        time.Advance(TimeSpan.FromMinutes(9));
        await client.LookupHashAsync("h3", CancellationToken.None);

        Assert.Single(logger.Entries);

        time.Advance(TimeSpan.FromMinutes(2));
        await client.LookupHashAsync("h4", CancellationToken.None);

        Assert.Equal(2, logger.Entries.Count);
    }

    [Fact]
    public async Task QuotaExceeded_FifthRequestInMinuteIsNotSent()
    {
        var time = new FakeTimeProvider();
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(0, 0, 35, 0));
        var limiter = new RateLimiter(4, 500, time);
        var client = CreateClient(handler, limiter: limiter, timeProvider: time);

        for (int i = 0; i < 4; i++)
            Assert.NotNull(await client.LookupHashAsync($"hash{i}", CancellationToken.None));

        var fifth = await client.LookupHashAsync("hash4", CancellationToken.None);

        Assert.Null(fifth);
        Assert.Equal(4, handler.Requests.Count);
    }

    [Fact]
    public async Task WithoutApiKey_ClientIsInactive_SendsNoHttpAndLogsNoError()
    {
        var logger = new CapturingLogger<VirusTotalClient>();
        var handler = FakeHttpHandler.WithStatus(HttpStatusCode.OK);
        var client = CreateClient(handler, apiKey: null, logger: logger);

        Assert.False(client.HasApiKey);
        Assert.False(client.IsActive);
        Assert.Null(await client.LookupHashAsync("abc", CancellationToken.None));
        Assert.Empty(handler.Requests);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task ApiKey_NeverAppearsInAnyLogMessageOrException()
    {
        var time = new FakeTimeProvider();
        var logger = new CapturingLogger<VirusTotalClient>();
        var handler = new FakeHttpHandler((req, _) =>
        {
            var leaked = req.Headers.GetValues("x-apikey").First();
            throw new HttpRequestException($"Erreur simulée contenant {leaked}");
        });
        var client = CreateClient(handler, apiKey: TestApiKey, logger: logger, timeProvider: time);

        var ex = await Record.ExceptionAsync(() => client.LookupHashAsync("abc", CancellationToken.None));

        Assert.Null(ex);
        Assert.NotEmpty(logger.Entries);
        foreach (var entry in logger.Entries)
        {
            Assert.DoesNotContain(TestApiKey, entry.Message, StringComparison.Ordinal);
            if (entry.Exception is not null)
                Assert.DoesNotContain(TestApiKey, entry.Exception.ToString(), StringComparison.Ordinal);
        }
    }
}
