using System.Collections.Concurrent;
using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Detection.D04;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit;
using Xunit;

namespace JArvIs.Tests.Detection.D04;

public class EmailDetectorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jarvis-d04-" + Guid.NewGuid().ToString("N"));

    public EmailDetectorTests() => Directory.CreateDirectory(_root);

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

    private static async Task WaitUntilAsync(Func<bool> condition, int seconds = 5)
    {
        var limit = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow > limit) throw new TimeoutException("Condition jamais atteinte");
            await Task.Delay(20);
        }
    }

    private string WriteEml(string? attachment, string? html)
    {
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse("Alice <alice@example.com>"));
        message.To.Add(MailboxAddress.Parse("bob@example.org"));
        message.Subject = "Test";
        var body = new BodyBuilder { TextBody = "Bonjour", HtmlBody = html };
        if (attachment is not null) body.Attachments.Add(attachment, new byte[] { 1, 2, 3 });
        message.Body = body.ToMessageBody();

        var path = Path.Combine(_root, Guid.NewGuid() + ".eml");
        using var stream = File.Create(path);
        message.WriteTo(stream);
        return path;
    }

    private static SecurityEvent Dropped(string path) =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, "D04.Email", "EmailDropped", null, path, null,
            new Dictionary<string, string>());

    private (EmailDetector detector, FakePublisher publisher) NewDetector(TimeSpan? cleanup = null)
    {
        var publisher = new FakePublisher();
        var detector = new EmailDetector(new EmlAnalyzer(), publisher, Path.Combine(_root, "tmp"),
            NullLogger<EmailDetector>.Instance, cleanup ?? TimeSpan.FromMinutes(10));
        return (detector, publisher);
    }

    [Fact]
    public void Handles_only_EmailDropped_with_a_path()
    {
        var (detector, _) = NewDetector();
        Assert.True(detector.Handles(Dropped(@"C:\x\a.eml")));
        Assert.False(detector.Handles(Dropped("") with { Path = null }));
        Assert.False(detector.Handles(Dropped(@"C:\x\a.eml") with { Kind = "FileCreated" }));
    }

    [Fact]
    public async Task Attachment_is_written_and_sent_to_D01_with_ScanRequested()
    {
        var (detector, publisher) = NewDetector();

        var findings = await detector.AnalyzeAsync(Dropped(WriteEml("facture.pdf.exe", null)), CancellationToken.None);

        Assert.Contains(findings, f => f.RuleId == "D04-ATTACH-DOUBLE-EXT");
        var scan = Assert.Single(publisher.Events, e => e.Kind == "ScanRequested");
        Assert.EndsWith("facture.pdf.exe", scan.Path);
        Assert.True(File.Exists(scan.Path));
        Assert.Equal("email", scan.Data["Origin"]);
    }

    [Fact]
    public async Task Attachment_folder_is_deleted_after_the_delay()
    {
        var (detector, publisher) = NewDetector(TimeSpan.FromMilliseconds(200));

        await detector.AnalyzeAsync(Dropped(WriteEml("rapport.docm", null)), CancellationToken.None);

        var path = publisher.Events.Single(e => e.Kind == "ScanRequested").Path!;
        await WaitUntilAsync(() => !File.Exists(path));
    }

    [Fact]
    public async Task Links_are_sent_to_D05_with_UrlObserved()
    {
        var (detector, publisher) = NewDetector();

        await detector.AnalyzeAsync(
            Dropped(WriteEml(null, "<a href=\"http://x.example/a\">voir</a>")), CancellationToken.None);

        var url = Assert.Single(publisher.Events, e => e.Kind == "UrlObserved");
        Assert.Equal("http://x.example/a", url.Data["Url"]);
        Assert.Equal("email", url.Data["Origin"]);
    }

    [Fact]
    public async Task A_file_that_is_not_an_eml_gives_no_finding_and_no_event()
    {
        var (detector, publisher) = NewDetector();
        var path = Path.Combine(_root, "note.txt");
        File.WriteAllText(path, "rien");

        var findings = await detector.AnalyzeAsync(Dropped(path), CancellationToken.None);

        Assert.Empty(findings);
        Assert.Empty(publisher.Events);
    }

    [Fact]
    public async Task AnalyzeEmail_returns_the_verdict_and_needs_no_admin()
    {
        var handler = new EmailIpcHandler(new EmlAnalyzer());
        Assert.False(handler.RequiresAdmin("AnalyzeEmail"));
        Assert.Contains("AnalyzeEmail", handler.MessageTypes);

        var payload = JsonSerializer.SerializeToElement(new { path = WriteEml("facture.pdf.exe", null) });
        var result = await handler.HandleAsync("AnalyzeEmail", payload, CancellationToken.None);

        var json = JsonSerializer.SerializeToElement(result);
        Assert.Equal("Dangereux", json.GetProperty("verdict").GetString());
        Assert.True(json.GetProperty("findings").GetArrayLength() > 0);
    }

    [Fact]
    public async Task AnalyzeEmail_without_a_path_is_explicit()
    {
        var handler = new EmailIpcHandler(new EmlAnalyzer());

        var result = await handler.HandleAsync("AnalyzeEmail", JsonDocument.Parse("{}").RootElement, CancellationToken.None);

        var json = JsonSerializer.SerializeToElement(result);
        Assert.Equal("Non analysable", json.GetProperty("verdict").GetString());
    }

    [Fact]
    public async Task InboxWatcher_publishes_EmailDropped_for_an_eml_only()
    {
        var inbox = Path.Combine(_root, "inbox");
        var publisher = new FakePublisher();
        var watcher = new InboxWatcher(inbox, NullLogger<InboxWatcher>.Instance, TimeSpan.FromMilliseconds(50));
        await watcher.StartAsync(publisher, CancellationToken.None);
        try
        {
            File.WriteAllText(Path.Combine(inbox, "a.eml"), "From: a@example.com\r\n\r\nbonjour");
            await WaitUntilAsync(() => publisher.Events.Any(e => e.Kind == "EmailDropped"));

            File.WriteAllText(Path.Combine(inbox, "b.txt"), "pas un mail");
            await Task.Delay(700);

            var dropped = Assert.Single(publisher.Events);
            Assert.EndsWith("a.eml", dropped.Path);
            Assert.Equal("D04.Email", dropped.Source);
        }
        finally
        {
            await watcher.StopAsync(CancellationToken.None);
        }
    }
}