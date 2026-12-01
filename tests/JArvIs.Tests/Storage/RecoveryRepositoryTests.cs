using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class RecoveryRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static RecoverySecret Secret(byte seed, DateTimeOffset? at = null) =>
        new(new byte[] { seed, 1, 2 }, new byte[] { seed, 3, 4 }, new byte[] { seed, 5, 6 }, at ?? DateTimeOffset.UtcNow);

    private static IReadOnlyList<(byte[] Hash, byte[] Salt)> Codes(byte seed, int count) =>
        Enumerable.Range(0, count).Select(i => (new byte[] { seed, (byte)i }, new byte[] { (byte)i, seed })).ToList();

    [Fact]
    public async Task On_an_empty_base_nobody_is_enrolled()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new RecoveryRepository(temp.Db);

        Assert.Null(await repo.GetSecretAsync(Ct));
        Assert.Equal(0, await repo.CountUnusedCodesAsync(Ct));
        Assert.Empty(await repo.ListCodesAsync(Ct));
    }

    [Fact]
    public async Task Enrollment_round_trips_the_secret_and_the_codes()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new RecoveryRepository(temp.Db);
        var at = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        await repo.ReplaceEnrollmentAsync(Secret(7, at), Codes(7, 3), Ct);

        var stored = await repo.GetSecretAsync(Ct);
        Assert.NotNull(stored);
        Assert.Equal(new byte[] { 7, 1, 2 }, stored.PinHash);
        Assert.Equal(new byte[] { 7, 3, 4 }, stored.PinSalt);
        Assert.Equal(new byte[] { 7, 5, 6 }, stored.TotpSecretProtected);
        Assert.Equal(at, stored.EnrolledAt);
        Assert.Equal(3, (await repo.ListCodesAsync(Ct)).Count);
        Assert.Equal(3, await repo.CountUnusedCodesAsync(Ct));
    }

    [Fact]
    public async Task A_new_enrollment_replaces_the_previous_one_completely()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new RecoveryRepository(temp.Db);
        await repo.ReplaceEnrollmentAsync(Secret(1), Codes(1, 3), Ct);

        await repo.ReplaceEnrollmentAsync(Secret(2), Codes(2, 2), Ct);

        Assert.Equal(new byte[] { 2, 1, 2 }, (await repo.GetSecretAsync(Ct))!.PinHash);
        var codes = await repo.ListCodesAsync(Ct);
        Assert.Equal(2, codes.Count);
        Assert.All(codes, c => Assert.Equal(2, c.CodeHash[0]));
    }

    [Fact]
    public async Task Regenerating_codes_keeps_the_secret()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new RecoveryRepository(temp.Db);
        await repo.ReplaceEnrollmentAsync(Secret(1), Codes(1, 3), Ct);

        await repo.ReplaceCodesAsync(Codes(9, 5), Ct);

        Assert.Equal(new byte[] { 1, 1, 2 }, (await repo.GetSecretAsync(Ct))!.PinHash);
        var codes = await repo.ListCodesAsync(Ct);
        Assert.Equal(5, codes.Count);
        Assert.All(codes, c => Assert.Equal(9, c.CodeHash[0]));
    }

    [Fact]
    public async Task A_code_can_be_used_only_once()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new RecoveryRepository(temp.Db);
        await repo.ReplaceEnrollmentAsync(Secret(1), Codes(1, 3), Ct);
        var first = (await repo.ListCodesAsync(Ct))[0];
        var usedAt = new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero);

        Assert.True(await repo.TryMarkCodeUsedAsync(first.Id, usedAt, Ct));
        Assert.False(await repo.TryMarkCodeUsedAsync(first.Id, usedAt.AddMinutes(1), Ct));

        Assert.Equal(2, await repo.CountUnusedCodesAsync(Ct));
        var reread = (await repo.ListCodesAsync(Ct)).Single(c => c.Id == first.Id);
        Assert.Equal(usedAt, reread.UsedAt);
    }

    [Fact]
    public async Task Ten_simultaneous_uses_of_one_code_succeed_exactly_once()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new RecoveryRepository(temp.Db);
        await repo.ReplaceEnrollmentAsync(Secret(1), Codes(1, 1), Ct);
        var id = (await repo.ListCodesAsync(Ct))[0].Id;

        var results = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => repo.TryMarkCodeUsedAsync(id, DateTimeOffset.UtcNow, Ct)));

        Assert.Equal(1, results.Count(r => r));
    }

    [Fact]
    public async Task Marking_an_unknown_code_changes_nothing()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new RecoveryRepository(temp.Db);

        Assert.False(await repo.TryMarkCodeUsedAsync(999, DateTimeOffset.UtcNow, Ct));
    }

    [Fact]
    public async Task Attempts_are_listed_since_a_date_oldest_first()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new RecoveryRepository(temp.Db);
        var now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

        await repo.AddAttemptAsync(new RecoveryAttempt(now.AddMinutes(-30), "totp", false), Ct);
        await repo.AddAttemptAsync(new RecoveryAttempt(now.AddMinutes(-5), "code", false), Ct);
        await repo.AddAttemptAsync(new RecoveryAttempt(now.AddMinutes(-1), "totp", true), Ct);

        var recent = await repo.ListAttemptsSinceAsync(now.AddMinutes(-15), Ct);

        Assert.Equal(2, recent.Count);
        Assert.Equal("code", recent[0].Method);
        Assert.False(recent[0].Success);
        Assert.True(recent[1].Success);
        Assert.Equal(3, (await repo.ListAttemptsSinceAsync(now.AddHours(-1), Ct)).Count);
    }

    [Fact]
    public async Task A_new_enrollment_keeps_the_attempt_history()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new RecoveryRepository(temp.Db);
        var now = DateTimeOffset.UtcNow;
        await repo.AddAttemptAsync(new RecoveryAttempt(now, "totp", false), Ct);

        await repo.ReplaceEnrollmentAsync(Secret(1), Codes(1, 1), Ct);

        Assert.Single(await repo.ListAttemptsSinceAsync(now.AddMinutes(-1), Ct));
    }
}