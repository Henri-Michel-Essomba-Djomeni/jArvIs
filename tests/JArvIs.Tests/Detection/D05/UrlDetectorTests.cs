using System.Collections.Concurrent;
using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Detection.D05;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace JArvIs.Tests.Detection.D05;

public class UrlDetectorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jarvis-d05-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* nettoyage au mieux */ }
    }

    private sealed class FakePublisher : IEventPublisher
    {
        public ConcurrentQueue<SecurityEvent> Events { get; } = new();

        public ValueTask PublishAsync(SecurityEvent securityEvent, CancellationToken ct = default)
        {
            Events.Enqueue(securityEvent);
            return ValueTask.CompletedTask;
        }
    }

    private static readonly DomainLists Lists = new(badDomains: new[] { "malware-demo.example" });

    private static SecurityEvent Event(string kind, params (string key, string value)[] data) =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, "Test", kind, null, null, null,
            data.ToDictionary(d => d.key, d => d.value));

    private static UrlDetector NewDetector() => new(new UrlAnalyzer(Lists), NullLogger<UrlDetector>.Instance);

    [Fact]
    public void Handles_UrlObserved_and_FileDownloaded_with_an_address_only()
    {
        var detector = NewDetector();
        Assert.True(detector.Handles(Event("UrlObserved", ("Url", "https://a.example"))));
        Assert.True(detector.Handles(Event("FileDownloaded", ("HostUrl", "https://a.example"))));
        Assert.True(detector.Handles(Event("FileDownloaded", ("ReferrerUrl", "https://a.example"))));
        Assert.False(detector.Handles(Event("FileDownloaded")));
        Assert.False(detector.Handles(Event("UrlObserved")));
        Assert.False(detector.Handles(Event("ProcessStarted", ("Url", "https://a.example"))));
    }

    [Fact]
    public async Task UrlObserved_with_a_bad_domain_gives_a_finding()
    {
        var findings = await NewDetector().AnalyzeAsync(
            Event("UrlObserved", ("Url", "https://malware-demo.example/x")), CancellationToken.None);

        Assert.Contains(findings, f => f.RuleId == "D05-BAD-DOMAIN");
    }

    [Fact]
    public async Task FileDownloaded_from_a_bad_domain_gives_a_finding()
    {
        var findings = await NewDetector().AnalyzeAsync(
            Event("FileDownloaded", ("HostUrl", "https://dl.malware-demo.example/setup.exe")), CancellationToken.None);

        Assert.Contains(findings, f => f.RuleId == "D05-BAD-DOMAIN");
    }

    [Fact]
    public async Task Host_and_referrer_are_both_judged_without_duplicate_rules()
    {
        var findings = await NewDetector().AnalyzeAsync(
            Event("FileDownloaded",
                ("HostUrl", "https://malware-demo.example/a"),
                ("ReferrerUrl", "https://malware-demo.example/b")), CancellationToken.None);

        Assert.Single(findings, f => f.RuleId == "D05-BAD-DOMAIN");
    }

    [Fact]
    public async Task A_harmless_address_gives_no_finding()
    {
        var findings = await NewDetector().AnalyzeAsync(
            Event("UrlObserved", ("Url", "https://www.microsoft.com/fr-fr")), CancellationToken.None);

        Assert.Empty(findings);
    }

    [Fact]
    public async Task CheckUrl_returns_the_verdict_and_publishes_UrlObserved()
    {
        var publisher = new FakePublisher();
        var handler = new UrlIpcHandler(new UrlAnalyzer(Lists), publisher);
        Assert.False(handler.RequiresAdmin("CheckUrl"));
        Assert.Contains("CheckUrl", handler.MessageTypes);

        var payload = JsonSerializer.SerializeToElement(
            new { url = "https://microsooft-login.example/verify", origin = "clipboard" });
        var result = await handler.HandleAsync("CheckUrl", payload, CancellationToken.None);

        var json = JsonSerializer.SerializeToElement(result);
        Assert.Equal("Dangereux", json.GetProperty("verdict").GetString());
        var published = Assert.Single(publisher.Events);
        Assert.Equal("UrlObserved", published.Kind);
        Assert.Equal("clipboard", published.Data["Origin"]);
        Assert.Equal("https://microsooft-login.example/verify", published.Data["Url"]);
    }

    [Fact]
    public async Task CheckUrl_defaults_to_the_user_origin()
    {
        var publisher = new FakePublisher();
        var handler = new UrlIpcHandler(new UrlAnalyzer(Lists), publisher);

        await handler.HandleAsync("CheckUrl",
            JsonSerializer.SerializeToElement(new { url = "https://exemple.example/", origin = "autre" }),
            CancellationToken.None);

        Assert.Equal("user", Assert.Single(publisher.Events).Data["Origin"]);
    }

    [Fact]
    public async Task CheckUrl_without_an_address_is_explicit_and_publishes_nothing()
    {
        var publisher = new FakePublisher();
        var handler = new UrlIpcHandler(new UrlAnalyzer(Lists), publisher);

        var result = await handler.HandleAsync("CheckUrl", JsonDocument.Parse("{}").RootElement, CancellationToken.None);

        Assert.Equal("Non analysable", JsonSerializer.SerializeToElement(result).GetProperty("verdict").GetString());
        Assert.Empty(publisher.Events);
    }

    [Fact]
    public async Task CheckUrl_with_an_invalid_address_publishes_nothing()
    {
        var publisher = new FakePublisher();
        var handler = new UrlIpcHandler(new UrlAnalyzer(Lists), publisher);

        await handler.HandleAsync("CheckUrl",
            JsonSerializer.SerializeToElement(new { url = "pas une adresse" }), CancellationToken.None);

        Assert.Empty(publisher.Events);
    }

    // ---- Listes ----

    [Fact]
    public void Default_lists_contain_the_brands_of_the_dossier()
    {
        var lists = DomainLists.Load(null);
        Assert.Contains("microsoft.com", lists.Brands);
        Assert.Contains("mtn.cm", lists.Brands);
        Assert.Contains("co.uk", lists.TwoLevelSuffixes);
    }

    [Fact]
    public void Lists_are_read_from_files_ignoring_comments_and_blank_lines()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "brands.txt"), "# marques\r\n  Example.com \r\n\r\nautre.cm\r\n");
        File.WriteAllText(Path.Combine(_root, "bad-domains.txt"), "mauvais.example\r\n");

        var lists = DomainLists.Load(_root);

        Assert.Equal(2, lists.Brands.Count);
        Assert.Contains("example.com", lists.Brands);
        Assert.Contains("mauvais.example", lists.BadDomains);
        Assert.Contains("co.uk", lists.TwoLevelSuffixes);   // fichier absent : liste par défaut
    }
}