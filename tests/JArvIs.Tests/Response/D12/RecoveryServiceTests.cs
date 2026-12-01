using System.Text.RegularExpressions;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Response.D12;
using JArvIs.Tests.Helpers;
using Xunit;

namespace JArvIs.Tests.Response.D12;

public class RecoveryServiceTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private const string Pin = "pin-secret-4321";
    private const string Account = "jarvis-test";

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }

    private sealed class FakeJournal : IJournal
    {
        public List<JournalEntry> Entries { get; } = new();

        public Task AppendAsync(JournalEntry entry, CancellationToken ct)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<JournalEntry>> QueryAsync(JournalQuery query, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<JournalEntry>>(Entries);
    }

    private sealed class XorProtector : ISecretProtector
    {
        public byte[] Protect(byte[] data) => data.Select(b => (byte)(b ^ 0x5A)).ToArray();
        public byte[] Unprotect(byte[] data) => Protect(data);
    }

    private sealed class FakeResetter : ILocalAccountResetter
    {
        public List<(string Account, string Password, bool Force)> Calls { get; } = new();
        public Func<string, AccountResetOutcome> Outcome { get; set; } = _ => AccountResetOutcome.Done;

        public AccountResetOutcome Reset(string account, string password, bool forceChangeAtLogon)
        {
            Calls.Add((account, password, forceChangeAtLogon));
            return Outcome(account);
        }
    }

    private sealed class Env : IDisposable
    {
        public required TempDatabase Temp { get; init; }
        public required RecoveryRepository Repo { get; init; }
        public required FakeJournal Journal { get; init; }
        public required FakeResetter Resetter { get; init; }
        public required ManualTime Time { get; init; }
        public required RecoveryService Service { get; init; }

        public static async Task<Env> CreateAsync()
        {
            var temp = await TestStorage.CreateMigratedAsync();
            var repo = new RecoveryRepository(temp.Db);
            var journal = new FakeJournal();
            var resetter = new FakeResetter();
            var time = new ManualTime();
            var service = new RecoveryService(repo, journal, new XorProtector(), resetter,
                RecoveryPolicy.Default, time, "PC-TEST", pinIterations: 1000, codeIterations: 1000);
            return new Env { Temp = temp, Repo = repo, Journal = journal, Resetter = resetter, Time = time, Service = service };
        }

        public void Dispose() => Temp.Dispose();

        public string[] JournalText => Journal.Entries.Select(e => e.Message + " " + e.DataJson).ToArray();
    }

    /// <summary>Enrôle et renvoie la clé TOTP (lue dans l'adresse otpauth) et les codes de secours.</summary>
    private static async Task<(byte[] Key, IReadOnlyList<string> Codes, string Uri)> EnrollAsync(Env env, string pin = Pin)
    {
        var result = await env.Service.EnrollAsync(pin, Ct);
        Assert.Null(result.Error);
        var secret = Regex.Match(result.OtpAuthUri!, "secret=([A-Z2-7]+)").Groups[1].Value;
        return (Base32.Decode(secret), result.Codes!, result.OtpAuthUri!);
    }

    private static string TotpNow(Env env, byte[] key, int stepOffset = 0) =>
        Totp.Compute(key, Totp.CounterAt(env.Time.GetUtcNow()) + stepOffset);

    private static RecoveryVerifyRequest Totp6(string code, string pin = Pin, string account = Account, string? newPassword = null) =>
        new(account, pin, "totp", code, newPassword);

    private static RecoveryVerifyRequest Code(string code, string pin = Pin, string account = Account) =>
        new(account, pin, "code", code, null);

    // ---- Enrôlement ----

    [Fact]
    public async Task Enroll_returns_the_otpauth_address_and_ten_codes_once()
    {
        using var env = await Env.CreateAsync();

        var (key, codes, uri) = await EnrollAsync(env);

        Assert.StartsWith("otpauth://totp/jArvIs:PC-TEST?secret=", uri);
        Assert.EndsWith("&issuer=jArvIs&digits=6&period=30", uri);
        Assert.Equal(20, key.Length);
        Assert.Equal(10, codes.Count);
        Assert.Equal(10, codes.Distinct().Count());
    }

    [Fact]
    public async Task Enroll_stores_hashes_and_a_protected_secret_never_the_clear_values()
    {
        using var env = await Env.CreateAsync();
        var (key, codes, _) = await EnrollAsync(env);

        var stored = await env.Repo.GetSecretAsync(Ct);
        Assert.NotNull(stored);
        Assert.NotEqual(key, stored.TotpSecretProtected);               // protégé
        Assert.Equal(key, new XorProtector().Unprotect(stored.TotpSecretProtected));
        Assert.Equal(PinHasher.HashSize, stored.PinHash.Length);        // empreinte, pas le PIN
        var rows = await env.Repo.ListCodesAsync(Ct);
        Assert.Equal(10, rows.Count);
        Assert.All(rows, r => Assert.Equal(PinHasher.HashSize, r.CodeHash.Length));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1234567")]
    [InlineData(null)]
    public async Task A_pin_shorter_than_8_characters_is_refused_and_nothing_is_stored(string? pin)
    {
        using var env = await Env.CreateAsync();

        var result = await env.Service.EnrollAsync(pin, Ct);

        Assert.Equal("pin_too_short", result.Error);
        Assert.False((await env.Service.GetStatusAsync(Ct)).Enrolled);
    }

    [Fact]
    public async Task Status_reports_enrollment_and_unused_codes()
    {
        using var env = await Env.CreateAsync();
        Assert.False((await env.Service.GetStatusAsync(Ct)).Enrolled);

        var (key, codes, _) = await EnrollAsync(env);
        await env.Service.VerifyAsync(Code(codes[0]), Ct);

        var status = await env.Service.GetStatusAsync(Ct);
        Assert.True(status.Enrolled);
        Assert.Equal(9, status.UnusedCodes);
    }

    [Fact]
    public async Task A_new_enrollment_replaces_the_previous_one()
    {
        using var env = await Env.CreateAsync();
        var first = await EnrollAsync(env, "ancien-pin-1111");
        await EnrollAsync(env, "nouveau-pin-2222");

        var withOldPin = await env.Service.VerifyAsync(Totp6(TotpNow(env, first.Key), "ancien-pin-1111"), Ct);

        Assert.Equal("invalid_credentials", withOldPin.Error);
    }

    // ---- Vérification ----

    [Fact]
    public async Task Verify_without_enrollment_says_not_enrolled()
    {
        using var env = await Env.CreateAsync();

        var result = await env.Service.VerifyAsync(Totp6("123456"), Ct);

        Assert.Equal("not_enrolled", result.Error);
    }

    [Fact]
    public async Task Good_pin_and_totp_reset_the_account_with_a_temporary_password_and_a_warning()
    {
        using var env = await Env.CreateAsync();
        var (key, _, _) = await EnrollAsync(env);

        var result = await env.Service.VerifyAsync(Totp6(TotpNow(env, key)), Ct);

        Assert.Null(result.Error);
        Assert.True(result.Reset);
        Assert.Matches("^[A-Za-z0-9]{16}$", result.TemporaryPassword);
        Assert.Contains("EFS", result.Warning);
        var call = Assert.Single(env.Resetter.Calls);
        Assert.Equal(Account, call.Account);
        Assert.Equal(result.TemporaryPassword, call.Password);
        Assert.True(call.Force);   // changement obligatoire à la prochaine ouverture de session
    }

    [Fact]
    public async Task A_chosen_password_is_used_and_not_returned()
    {
        using var env = await Env.CreateAsync();
        var (key, _, _) = await EnrollAsync(env);

        var result = await env.Service.VerifyAsync(Totp6(TotpNow(env, key), newPassword: "Nouveau-MdP-777!"), Ct);

        Assert.True(result.Reset);
        Assert.Null(result.TemporaryPassword);
        Assert.Equal("Nouveau-MdP-777!", Assert.Single(env.Resetter.Calls).Password);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Totp_within_one_step_is_accepted(int offset)
    {
        using var env = await Env.CreateAsync();
        var (key, _, _) = await EnrollAsync(env);

        var result = await env.Service.VerifyAsync(Totp6(TotpNow(env, key, offset)), Ct);

        Assert.True(result.Reset);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(2)]
    public async Task Totp_two_steps_away_is_refused(int offset)
    {
        using var env = await Env.CreateAsync();
        var (key, _, _) = await EnrollAsync(env);

        var result = await env.Service.VerifyAsync(Totp6(TotpNow(env, key, offset)), Ct);

        Assert.Equal("invalid_credentials", result.Error);
        Assert.Empty(env.Resetter.Calls);
    }

    [Fact]
    public async Task Wrong_pin_wrong_factor_and_both_wrong_give_the_same_answer()
    {
        using var env = await Env.CreateAsync();
        var (key, _, _) = await EnrollAsync(env);
        // Trois échecs consécutifs verrouilleraient : on fait un seul essai par environnement.
        var wrongPin = await env.Service.VerifyAsync(Totp6(TotpNow(env, key), "mauvais-pin-0000"), Ct);

        using var env2 = await Env.CreateAsync();
        var (key2, _, _) = await EnrollAsync(env2);
        var wrongFactor = await env2.Service.VerifyAsync(Totp6("000000"), Ct);

        using var env3 = await Env.CreateAsync();
        await EnrollAsync(env3);
        var bothWrong = await env3.Service.VerifyAsync(Totp6("000000", "mauvais-pin-0000"), Ct);

        Assert.Equal(wrongPin, wrongFactor);
        Assert.Equal(wrongFactor, bothWrong);
        Assert.Equal("invalid_credentials", bothWrong.Error);
    }

    [Fact]
    public async Task A_bad_request_is_not_counted_as_an_attempt()
    {
        using var env = await Env.CreateAsync();
        await EnrollAsync(env);

        var result = await env.Service.VerifyAsync(new RecoveryVerifyRequest(Account, Pin, "sms", "123456", null), Ct);

        Assert.Equal("bad_request", result.Error);
        Assert.Empty(await env.Repo.ListAttemptsSinceAsync(env.Time.GetUtcNow().AddHours(-1), Ct));
    }

    // ---- Codes de secours ----

    [Fact]
    public async Task A_backup_code_works_once_in_any_spelling_and_then_is_refused()
    {
        using var env = await Env.CreateAsync();
        var (_, codes, _) = await EnrollAsync(env);

        var first = await env.Service.VerifyAsync(Code(codes[0].ToLowerInvariant().Replace("-", " ")), Ct);
        var second = await env.Service.VerifyAsync(Code(codes[0]), Ct);

        Assert.True(first.Reset);
        Assert.Equal("invalid_credentials", second.Error);
    }

    [Fact]
    public async Task A_backup_code_with_a_wrong_pin_is_not_consumed()
    {
        using var env = await Env.CreateAsync();
        var (_, codes, _) = await EnrollAsync(env);

        var wrong = await env.Service.VerifyAsync(Code(codes[0], "mauvais-pin-0000"), Ct);
        var right = await env.Service.VerifyAsync(Code(codes[0]), Ct);

        Assert.Equal("invalid_credentials", wrong.Error);
        Assert.True(right.Reset);
    }

    [Fact]
    public async Task Regenerating_codes_needs_the_pin_and_replaces_the_old_codes()
    {
        using var env = await Env.CreateAsync();
        var (_, oldCodes, _) = await EnrollAsync(env);

        var refused = await env.Service.RegenerateCodesAsync("mauvais-pin-0000", Ct);
        var accepted = await env.Service.RegenerateCodesAsync(Pin, Ct);

        Assert.Equal("invalid_credentials", refused.Error);
        Assert.Null(accepted.Error);
        Assert.Equal(10, accepted.Codes!.Count);
        Assert.Equal("invalid_credentials", (await env.Service.VerifyAsync(Code(oldCodes[0]), Ct)).Error);
        Assert.True((await env.Service.VerifyAsync(Code(accepted.Codes[0]), Ct)).Reset);
    }

    // ---- Verrouillage ----

    [Fact]
    public async Task Three_failures_lock_for_15_minutes_even_with_the_right_credentials_then_unlock()
    {
        using var env = await Env.CreateAsync();
        var (key, _, _) = await EnrollAsync(env);

        for (var i = 0; i < 3; i++)
        {
            var failure = await env.Service.VerifyAsync(Totp6("000000"), Ct);
            Assert.Equal("invalid_credentials", failure.Error);
        }

        var locked = await env.Service.VerifyAsync(Totp6(TotpNow(env, key)), Ct);
        Assert.Equal("locked", locked.Error);
        Assert.InRange(locked.MinutesLeft!.Value, 1, 15);
        Assert.Empty(env.Resetter.Calls);

        env.Time.Advance(TimeSpan.FromMinutes(14));
        Assert.Equal("locked", (await env.Service.VerifyAsync(Totp6(TotpNow(env, key)), Ct)).Error);

        env.Time.Advance(TimeSpan.FromMinutes(2));
        var unlocked = await env.Service.VerifyAsync(Totp6(TotpNow(env, key)), Ct);
        Assert.True(unlocked.Reset);
    }

    [Fact]
    public async Task Two_failures_do_not_lock()
    {
        using var env = await Env.CreateAsync();
        var (key, _, _) = await EnrollAsync(env);
        await env.Service.VerifyAsync(Totp6("000000"), Ct);
        await env.Service.VerifyAsync(Totp6("000000"), Ct);

        var result = await env.Service.VerifyAsync(Totp6(TotpNow(env, key)), Ct);

        Assert.True(result.Reset);
    }

    // ---- Comptes ----

    [Fact]
    public async Task An_unknown_or_non_local_account_returns_the_official_procedures()
    {
        using var env = await Env.CreateAsync();
        var (key, _, _) = await EnrollAsync(env);
        env.Resetter.Outcome = _ => AccountResetOutcome.NotFound;

        var result = await env.Service.VerifyAsync(Totp6(TotpNow(env, key), account: "compte-microsoft"), Ct);

        Assert.Null(result.Error);
        Assert.False(result.Reset);
        Assert.Equal(5, result.Procedures!.Count);
        Assert.Contains(result.Procedures, p => p.Contains("account.live.com/password/reset"));
        Assert.NotNull(result.Warning);
    }

    [Theory]
    [InlineData("Guest")]
    [InlineData("guest")]
    [InlineData("DefaultAccount")]
    [InlineData("WDAGUtilityAccount")]
    public async Task System_accounts_are_refused_without_touching_the_resetter(string account)
    {
        using var env = await Env.CreateAsync();
        var (key, _, _) = await EnrollAsync(env);

        var result = await env.Service.VerifyAsync(Totp6(TotpNow(env, key), account: account), Ct);

        Assert.Equal("account_refused", result.Error);
        Assert.Empty(env.Resetter.Calls);
    }

    [Fact]
    public async Task A_password_refused_by_windows_is_reported()
    {
        using var env = await Env.CreateAsync();
        var (key, _, _) = await EnrollAsync(env);
        env.Resetter.Outcome = _ => AccountResetOutcome.PasswordRejected;

        var result = await env.Service.VerifyAsync(Totp6(TotpNow(env, key), newPassword: "1234"), Ct);

        Assert.Equal("password_rejected", result.Error);
    }

    // ---- Journal ----

    [Fact]
    public async Task No_journal_line_contains_the_pin_a_code_or_a_password()
    {
        using var env = await Env.CreateAsync();
        var (key, codes, uri) = await EnrollAsync(env);
        const string chosenPassword = "Nouveau-MdP-777!";

        await env.Service.VerifyAsync(Totp6("000000", "mauvais-pin-0000"), Ct);                    // échec
        var generated = await env.Service.VerifyAsync(Code(codes[0]), Ct);                          // succès, mot de passe généré
        await env.Service.VerifyAsync(Totp6(TotpNow(env, key), newPassword: chosenPassword), Ct);   // succès, mot de passe choisi
        await env.Service.RegenerateCodesAsync(Pin, Ct);

        var secrets = new List<string> { Pin, "mauvais-pin-0000", chosenPassword, generated.TemporaryPassword!, uri };
        secrets.AddRange(codes);
        secrets.Add(Regex.Match(uri, "secret=([A-Z2-7]+)").Groups[1].Value);

        Assert.NotEmpty(env.Journal.Entries);
        Assert.All(env.Journal.Entries, e => Assert.Equal("Recovery", e.Category));
        foreach (var line in env.JournalText)
            foreach (var secret in secrets)
                Assert.DoesNotContain(secret, line);
    }
}