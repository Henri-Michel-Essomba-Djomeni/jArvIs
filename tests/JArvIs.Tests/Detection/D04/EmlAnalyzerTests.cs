using System.Diagnostics;
using JArvIs.Core.Models;
using JArvIs.Detection.D04;
using MimeKit;
using Xunit;

namespace JArvIs.Tests.Detection.D04;

public class EmlAnalyzerTests
{
    private static readonly EmlAnalyzer Analyzer = new();

    private static MimeMessage Msg(
        string from = "Alice <alice@example.com>", string? replyTo = null, string? html = null,
        string? text = "Bonjour, voici le compte rendu.", string subject = "Compte rendu",
        string? attachmentName = null, string? returnPath = null, string? authResults = null)
    {
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(from));
        message.To.Add(MailboxAddress.Parse("bob@example.org"));
        if (replyTo is not null) message.ReplyTo.Add(MailboxAddress.Parse(replyTo));
        if (returnPath is not null) message.Headers.Add("Return-Path", returnPath);
        if (authResults is not null) message.Headers.Add("Authentication-Results", authResults);
        message.Subject = subject;

        var body = new BodyBuilder { TextBody = text, HtmlBody = html };
        if (attachmentName is not null) body.Attachments.Add(attachmentName, new byte[] { 1, 2, 3 });
        message.Body = body.ToMessageBody();
        return message;
    }

    private static List<string> Rules(MimeMessage message) =>
        Analyzer.Analyze(message).Findings.Select(f => f.RuleId).ToList();

    [Fact]
    public void Authentication_failure_is_High()
    {
        var result = Analyzer.Analyze(Msg(authResults: "mx.example.org; spf=fail smtp.mailfrom=x"));
        var f = Assert.Single(result.Findings, x => x.RuleId == "D04-AUTH-FAIL");
        Assert.Equal(Severity.High, f.Severity);
        Assert.Equal(0.7, f.Confidence);
    }

    [Fact]
    public void Reply_to_with_another_domain_is_flagged()
        => Assert.Contains("D04-SPOOF-REPLYTO", Rules(Msg(replyTo: "attaquant@evil.example")));

    [Fact]
    public void Reply_to_with_same_domain_is_not_flagged()
        => Assert.DoesNotContain("D04-SPOOF-REPLYTO", Rules(Msg(replyTo: "autre@example.com")));

    [Fact]
    public void Return_path_with_another_domain_is_flagged()
        => Assert.Contains("D04-SPOOF-RETURNPATH", Rules(Msg(returnPath: "<bounce@evil.example>")));

    [Fact]
    public void Display_name_with_a_foreign_address_is_flagged()
        => Assert.Contains("D04-DISPLAY-NAME", Rules(Msg(from: "\"support@banque.example\" <x@evil.example>")));

    [Fact]
    public void Link_whose_text_shows_another_domain_is_flagged()
        => Assert.Contains("D04-LINK-MISMATCH", Rules(Msg(
            html: "<p><a href=\"http://evil.example/login\">https://banque.example/compte</a></p>")));

    [Fact]
    public void Link_with_matching_text_is_not_a_mismatch()
        => Assert.DoesNotContain("D04-LINK-MISMATCH", Rules(Msg(
            html: "<a href=\"https://banque.example/compte\">https://www.banque.example/compte</a>")));

    [Fact]
    public void Link_with_plain_words_is_not_a_mismatch()
        => Assert.DoesNotContain("D04-LINK-MISMATCH", Rules(Msg(
            html: "<a href=\"https://banque.example/compte\">Cliquez ici</a>")));

    [Fact]
    public void Link_to_an_ip_address_is_flagged()
        => Assert.Contains("D04-LINK-IP", Rules(Msg(html: "<a href=\"http://203.0.113.50/login\">Connexion</a>")));

    [Fact]
    public void Link_with_punycode_is_flagged()
        => Assert.Contains("D04-LINK-PUNYCODE", Rules(Msg(html: "<a href=\"http://xn--pypal-4ve.example/\">PayPal</a>")));

    [Fact]
    public void Link_through_a_shortener_is_flagged()
        => Assert.Contains("D04-LINK-SHORTENER", Rules(Msg(html: "<a href=\"https://bit.ly/abc\">Voir</a>")));

    [Theory]
    [InlineData("setup.exe")]
    [InlineData("script.ps1")]
    [InlineData("image.iso")]
    public void Dangerous_attachment_is_flagged(string name)
        => Assert.Contains("D04-ATTACH-DANGEROUS", Rules(Msg(attachmentName: name)));

    [Fact]
    public void Double_extension_is_flagged_with_confidence_09()
    {
        var result = Analyzer.Analyze(Msg(attachmentName: "facture.pdf.exe"));
        var f = Assert.Single(result.Findings, x => x.RuleId == "D04-ATTACH-DOUBLE-EXT");
        Assert.Equal(0.9, f.Confidence);
    }

    [Fact]
    public void Macro_attachment_is_flagged_as_Medium()
    {
        var result = Analyzer.Analyze(Msg(attachmentName: "budget.xlsm"));
        var f = Assert.Single(result.Findings, x => x.RuleId == "D04-ATTACH-MACRO");
        Assert.Equal(Severity.Medium, f.Severity);
    }

    [Fact]
    public void Harmless_attachment_is_not_flagged()
        => Assert.Empty(Analyzer.Analyze(Msg(attachmentName: "photo.jpg")).Findings);

    [Fact]
    public void Two_urgency_words_are_flagged()
        => Assert.Contains("D04-URGENCY", Rules(Msg(
            subject: "Action requise", text: "Votre compte suspendu : vérifiez votre mot de passe immédiatement.")));

    [Fact]
    public void One_urgency_word_is_not_enough()
        => Assert.DoesNotContain("D04-URGENCY", Rules(Msg(text: "C'est urgent mais sans autre mot-clé.")));

    [Fact]
    public void Verdict_is_Dangerous_for_a_confident_High_finding()
        => Assert.Equal("Dangereux", Analyzer.Analyze(Msg(attachmentName: "facture.pdf.exe")).Verdict);

    [Fact]
    public void Verdict_is_Suspect_for_a_Medium_finding()
        => Assert.Equal("Suspect", Analyzer.Analyze(Msg(attachmentName: "budget.xlsm")).Verdict);

    [Fact]
    public void Verdict_is_nothing_unusual_for_a_clean_message()
        => Assert.Equal("Rien d'anormal", Analyzer.Analyze(Msg()).Verdict);

    [Fact]
    public void A_file_that_is_not_an_eml_gives_an_explicit_verdict()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
        File.WriteAllText(path, "pas un mail");
        try
        {
            var result = Analyzer.AnalyzeFile(path);
            Assert.Equal("Non analysable", result.Verdict);
            Assert.NotNull(result.Error);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_missing_file_gives_an_explicit_verdict()
        => Assert.Equal("Non analysable", Analyzer.AnalyzeFile(@"C:\jarvis-lab\inexistant.eml").Verdict);

    [Fact]
    public void A_corrupted_eml_does_not_throw()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".eml");
        File.WriteAllBytes(path, new byte[] { 0, 255, 1, 254, 0, 0, 13, 10, 200, 7 });
        try
        {
            var result = Analyzer.AnalyzeFile(path);
            Assert.NotNull(result.Verdict);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Pathological_html_of_5_MB_stops_before_3_seconds()
    {
        var html = string.Concat(Enumerable.Repeat("<a href=\"http://x.example/\">", 180_000)); // jamais refermé
        var message = Msg(html: html);

        var clock = Stopwatch.StartNew();
        var result = Analyzer.Analyze(message);
        clock.Stop();

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), $"Trop long : {clock.Elapsed}");
        Assert.NotNull(result.Verdict);
    }
}