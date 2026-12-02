using System.Text;
using System.Text.RegularExpressions;
using JArvIs.Response.D12;
using Xunit;

namespace JArvIs.Tests.Response.D12;

public class Base32Tests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("f", "MY")]
    [InlineData("fo", "MZXQ")]
    [InlineData("foo", "MZXW6")]
    [InlineData("foob", "MZXW6YQ")]
    [InlineData("fooba", "MZXW6YTB")]
    [InlineData("foobar", "MZXW6YTBOI")]
    public void Encode_matches_the_RFC_4648_vectors(string text, string expected)
        => Assert.Equal(expected, Base32.Encode(Encoding.ASCII.GetBytes(text)));

    [Fact]
    public void Decode_accepts_lowercase_spaces_and_padding()
        => Assert.Equal("foobar", Encoding.ASCII.GetString(Base32.Decode("mzxw 6ytb oi======")));

    [Fact]
    public void Random_bytes_survive_a_round_trip()
    {
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(20);
        Assert.Equal(bytes, Base32.Decode(Base32.Encode(bytes)));
    }

    [Fact]
    public void Decode_refuses_a_character_outside_the_alphabet()
        => Assert.Throws<FormatException>(() => Base32.Decode("MZXW1"));
}

public class TotpTests
{
    private static readonly byte[] Key = Encoding.ASCII.GetBytes("12345678901234567890");

    // Vecteurs RFC 6238 (SHA-1), ramenés à 6 chiffres.
    [Theory]
    [InlineData(1L, "287082")]            // t = 59 s
    [InlineData(37037036L, "081804")]     // t = 1111111109 s
    [InlineData(37037037L, "050471")]     // t = 1111111111 s
    [InlineData(41152263L, "005924")]     // t = 1234567890 s
    [InlineData(66666666L, "279037")]     // t = 2000000000 s
    public void Compute_matches_the_RFC_6238_vectors(long counter, string expected)
        => Assert.Equal(expected, Totp.Compute(Key, counter));

    [Fact]
    public void Counter_is_unix_seconds_divided_by_30()
    {
        Assert.Equal(1L, Totp.CounterAt(DateTimeOffset.FromUnixTimeSeconds(59)));
        Assert.Equal(2L, Totp.CounterAt(DateTimeOffset.FromUnixTimeSeconds(60)));
    }

    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_010);

    private static string CodeAt(int stepOffset) => Totp.Compute(Key, Totp.CounterAt(Now) + stepOffset);

    [Fact]
    public void Current_code_is_accepted()
        => Assert.True(Totp.Verify(Key, CodeAt(0), Now, toleranceSteps: 1));

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void One_step_of_drift_is_accepted_with_tolerance_1(int offset)
        => Assert.True(Totp.Verify(Key, CodeAt(offset), Now, toleranceSteps: 1));

    [Theory]
    [InlineData(-2)]
    [InlineData(2)]
    public void Two_steps_of_drift_are_refused_with_tolerance_1(int offset)
        => Assert.False(Totp.Verify(Key, CodeAt(offset), Now, toleranceSteps: 1));

    [Fact]
    public void Without_tolerance_only_the_current_step_counts()
    {
        Assert.True(Totp.Verify(Key, CodeAt(0), Now, toleranceSteps: 0));
        Assert.False(Totp.Verify(Key, CodeAt(1), Now, toleranceSteps: 0));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    public void Malformed_codes_are_refused(string? code)
        => Assert.False(Totp.Verify(Key, code, Now, toleranceSteps: 1));
}

public class PinHasherTests
{
    [Fact]
    public void Hash_uses_a_16_byte_salt_and_a_32_byte_hash()
    {
        var (hash, salt) = PinHasher.Hash("pin-de-test-1234", iterations: 1000);
        Assert.Equal(PinHasher.SaltSize, salt.Length);
        Assert.Equal(PinHasher.HashSize, hash.Length);
    }

    [Fact]
    public void Same_pin_gives_different_hashes_with_different_salts()
    {
        var first = PinHasher.Hash("pin-de-test-1234", iterations: 1000);
        var second = PinHasher.Hash("pin-de-test-1234", iterations: 1000);
        Assert.NotEqual(first.Hash, second.Hash);
        Assert.NotEqual(first.Salt, second.Salt);
    }

    [Fact]
    public void Verify_accepts_the_right_pin_and_refuses_a_wrong_one()
    {
        var (hash, salt) = PinHasher.Hash("pin-de-test-1234", iterations: 1000);
        Assert.True(PinHasher.Verify("pin-de-test-1234", hash, salt, iterations: 1000));
        Assert.False(PinHasher.Verify("pin-de-test-9999", hash, salt, iterations: 1000));
    }

    [Fact]
    public void The_pin_is_hashed_with_600000_iterations_by_default()
    {
        Assert.Equal(600_000, PinHasher.PinIterations);
        var (hash, salt) = PinHasher.Hash("pin-de-test-1234");
        Assert.True(PinHasher.Verify("pin-de-test-1234", hash, salt));
    }
}

public class RecoveryCodesTests
{
    private static readonly Regex Format = new("^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$");

    [Fact]
    public void Generated_code_has_the_XXXX_XXXX_XXXX_format()
        => Assert.Matches(Format, RecoveryCodes.Generate());

    [Fact]
    public void A_set_has_10_different_well_formed_codes()
    {
        var codes = RecoveryCodes.GenerateSet();
        Assert.Equal(10, codes.Count);
        Assert.Equal(10, codes.Distinct().Count());
        Assert.All(codes, code => Assert.Matches(Format, code));
    }

    [Theory]
    [InlineData("abcd efgh jkmn", "ABCD-EFGH-JKMN")]
    [InlineData("ABCDEFGHJKMN", "ABCD-EFGH-JKMN")]
    [InlineData(" abcd-efgh-jkmn ", "ABCD-EFGH-JKMN")]
    public void Normalize_accepts_case_spaces_and_missing_dashes(string input, string expected)
        => Assert.Equal(expected, RecoveryCodes.Normalize(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABCD-EFGH")]
    [InlineData("ABCD-EFGH-JKMI")]   // « I » n'est pas dans l'alphabet
    [InlineData("ABCD-EFGH-JKM0")]   // « 0 » non plus
    public void Normalize_refuses_malformed_codes(string? input)
        => Assert.Null(RecoveryCodes.Normalize(input));

    [Fact]
    public void Verify_accepts_the_code_in_any_spelling_and_refuses_another()
    {
        var code = RecoveryCodes.Generate();
        var (hash, salt) = RecoveryCodes.Hash(code);

        Assert.True(RecoveryCodes.Verify(code, hash, salt));
        Assert.True(RecoveryCodes.Verify(code.ToLowerInvariant().Replace("-", " "), hash, salt));
        Assert.False(RecoveryCodes.Verify(RecoveryCodes.Generate(), hash, salt));
        Assert.False(RecoveryCodes.Verify("pas un code", hash, salt));
    }
}

public class RecoveryPolicyTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "jarvis-d12-" + Guid.NewGuid().ToString("N"));

    public RecoveryPolicyTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { /* nettoyage au mieux */ }
    }

    private string Write(string json)
    {
        var path = Path.Combine(_folder, Guid.NewGuid() + ".json");
        File.WriteAllText(path, json);
        return path;
    }

    [Fact]
    public void Defaults_match_the_dossier()
    {
        var policy = RecoveryPolicy.Default;
        Assert.Equal(8, policy.PinMinLength);
        Assert.Equal(3, policy.MaxAttempts);
        Assert.Equal(15, policy.LockoutMinutes);
        Assert.Equal(1, policy.TotpToleranceSteps);
        Assert.True(policy.ForceChangeAtLogon);
    }

    [Fact]
    public void A_missing_file_gives_the_defaults()
        => Assert.Equal(RecoveryPolicy.Default, RecoveryPolicy.Load(Path.Combine(_folder, "absent.json")));

    [Fact]
    public void A_broken_file_gives_the_defaults()
        => Assert.Equal(RecoveryPolicy.Default, RecoveryPolicy.Load(Write("{ pas du json")));

    [Fact]
    public void Values_are_read_from_the_file()
    {
        var policy = RecoveryPolicy.Load(Write(
            """{ "pinMinLength": 10, "maxAttempts": 5, "lockoutMinutes": 30, "totpToleranceSteps": 0, "forceChangeAtLogon": false }"""));

        Assert.Equal(10, policy.PinMinLength);
        Assert.Equal(5, policy.MaxAttempts);
        Assert.Equal(30, policy.LockoutMinutes);
        Assert.Equal(0, policy.TotpToleranceSteps);
        Assert.False(policy.ForceChangeAtLogon);
    }

    [Fact]
    public void Unsafe_values_are_brought_back_to_safe_limits()
    {
        var policy = RecoveryPolicy.Load(Write(
            """{ "pinMinLength": 4, "maxAttempts": 0, "lockoutMinutes": 0, "totpToleranceSteps": 5 }"""));

        Assert.Equal(8, policy.PinMinLength);
        Assert.Equal(1, policy.MaxAttempts);
        Assert.Equal(1, policy.LockoutMinutes);
        Assert.Equal(2, policy.TotpToleranceSteps);
    }
    [Fact]
    public void LoadOrCreate_writes_the_defaults_when_the_file_is_missing()
    {
        var path = Path.Combine(_folder, "sous-dossier", "recovery.json");

        var policy = RecoveryPolicy.LoadOrCreate(path);

        Assert.Equal(RecoveryPolicy.Default, policy);
        Assert.True(File.Exists(path));
        Assert.Equal(RecoveryPolicy.Default, RecoveryPolicy.Load(path));
    }

    [Fact]
    public void LoadOrCreate_does_not_overwrite_an_existing_file()
    {
        var path = Write("""{ "maxAttempts": 5 }""");

        var policy = RecoveryPolicy.LoadOrCreate(path);

        Assert.Equal(5, policy.MaxAttempts);
        Assert.Contains("5", File.ReadAllText(path));
    }
}