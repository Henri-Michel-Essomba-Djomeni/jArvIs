using System.Text.Json;
using System.Text.Json.Serialization;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Response.D12;
using JArvIs.Tests.Helpers;
using Xunit;

namespace JArvIs.Tests.Response.D12;

public class RecoveryIpcHandlerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    // Mêmes réglages que le service : camelCase, valeurs nulles omises.
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private sealed class NullJournal : IJournal
    {
        public Task AppendAsync(JournalEntry entry, CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<JournalEntry>> QueryAsync(JournalQuery query, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<JournalEntry>>(Array.Empty<JournalEntry>());
    }

    private sealed class XorProtector : ISecretProtector
    {
        public byte[] Protect(byte[] data) => data.Select(b => (byte)(b ^ 0x5A)).ToArray();
        public byte[] Unprotect(byte[] data) => Protect(data);
    }

    private sealed class OkResetter : ILocalAccountResetter
    {
        public AccountResetOutcome Reset(string account, string password, bool forceChangeAtLogon) =>
            AccountResetOutcome.Done;
    }

    private static async Task<(TempDatabase Temp, RecoveryIpcHandler Handler)> CreateAsync()
    {
        var temp = await TestStorage.CreateMigratedAsync();
        var service = new RecoveryService(
            new RecoveryRepository(temp.Db), new NullJournal(), new XorProtector(), new OkResetter(),
            RecoveryPolicy.Default, TimeProvider.System, "PC-TEST", pinIterations: 1000, codeIterations: 1000);
        return (temp, new RecoveryIpcHandler(service));
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

    private static async Task<JsonElement> CallAsync(RecoveryIpcHandler handler, string type, string payload)
    {
        var result = await handler.HandleAsync(type, Json(payload), Ct);
        return JsonSerializer.SerializeToElement(result, Web);
    }

    [Fact]
    public async Task Both_messages_are_handled_and_reserved_to_administrators()
    {
        var (temp, handler) = await CreateAsync();
        using var _ = temp;

        Assert.Contains("RecoveryEnroll", handler.MessageTypes);
        Assert.Contains("RecoveryVerify", handler.MessageTypes);
        Assert.True(handler.RequiresAdmin("RecoveryEnroll"));
        Assert.True(handler.RequiresAdmin("RecoveryVerify"));
    }

    [Fact]
    public async Task Status_before_enrollment_says_not_enrolled()
    {
        var (temp, handler) = await CreateAsync();
        using var _ = temp;

        var answer = await CallAsync(handler, "RecoveryEnroll", """{"action":"status"}""");

        Assert.False(answer.GetProperty("enrolled").GetBoolean());
        Assert.Equal(0, answer.GetProperty("unusedCodes").GetInt32());
    }

    [Fact]
    public async Task Enroll_returns_the_address_and_ten_codes_in_camelCase_then_status_shows_enrolled()
    {
        var (temp, handler) = await CreateAsync();
        using var _ = temp;

        var enrolled = await CallAsync(handler, "RecoveryEnroll", """{"action":"enroll","pin":"pin-secret-4321"}""");
        var status = await CallAsync(handler, "RecoveryEnroll", """{"action":"status"}""");

        Assert.StartsWith("otpauth://totp/jArvIs:", enrolled.GetProperty("otpAuthUri").GetString());
        Assert.Equal(10, enrolled.GetProperty("codes").GetArrayLength());
        Assert.False(enrolled.TryGetProperty("error", out var ignoredError));   // valeur nulle omise
        Assert.True(status.GetProperty("enrolled").GetBoolean());
        Assert.Equal(10, status.GetProperty("unusedCodes").GetInt32());
    }

    [Fact]
    public async Task A_short_pin_is_refused()
    {
        var (temp, handler) = await CreateAsync();
        using var _ = temp;

        var answer = await CallAsync(handler, "RecoveryEnroll", """{"action":"enroll","pin":"1234"}""");

        Assert.Equal("pin_too_short", answer.GetProperty("error").GetString());
    }

    [Theory]
    [InlineData("RecoveryEnroll", """{"action":"inconnue"}""")]
    [InlineData("RecoveryEnroll", """{}""")]
    [InlineData("RecoveryEnroll", """[1,2]""")]
    [InlineData("RecoveryVerify", """[1,2]""")]
    public async Task Unknown_actions_and_malformed_payloads_give_bad_request(string type, string payload)
    {
        var (temp, handler) = await CreateAsync();
        using var _ = temp;

        var answer = await CallAsync(handler, type, payload);

        Assert.Equal("bad_request", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Verify_with_a_backup_code_resets_the_account_and_returns_a_temporary_password_and_the_warning()
    {
        var (temp, handler) = await CreateAsync();
        using var _ = temp;
        var enrolled = await CallAsync(handler, "RecoveryEnroll", """{"action":"enroll","pin":"pin-secret-4321"}""");
        var code = enrolled.GetProperty("codes")[0].GetString();

        var answer = await CallAsync(handler, "RecoveryVerify",
            $$"""{"account":"jarvis-test","pin":"pin-secret-4321","factor":"code","value":"{{code}}"}""");

        Assert.True(answer.GetProperty("reset").GetBoolean());
        Assert.Equal(16, answer.GetProperty("temporaryPassword").GetString()!.Length);
        Assert.Contains("EFS", answer.GetProperty("warning").GetString());
    }

    [Fact]
    public async Task Verify_with_a_wrong_pin_gives_invalid_credentials()
    {
        var (temp, handler) = await CreateAsync();
        using var _ = temp;
        var enrolled = await CallAsync(handler, "RecoveryEnroll", """{"action":"enroll","pin":"pin-secret-4321"}""");
        var code = enrolled.GetProperty("codes")[0].GetString();

        var answer = await CallAsync(handler, "RecoveryVerify",
            $$"""{"account":"jarvis-test","pin":"mauvais-pin-0000","factor":"code","value":"{{code}}"}""");

        Assert.Equal("invalid_credentials", answer.GetProperty("error").GetString());
        Assert.False(answer.GetProperty("reset").GetBoolean());
    }
}