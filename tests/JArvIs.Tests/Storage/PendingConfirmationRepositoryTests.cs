using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class PendingConfirmationRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task Add_ThenListPending_ReturnsIt_AndDuplicateIsIgnored()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new PendingConfirmationRepository(temp.Db, new ManualTimeProvider());
        var incident = Guid.NewGuid();

        await repo.AddAsync(incident, Ct);
        await repo.AddAsync(incident, Ct);

        var pending = Assert.Single(await repo.ListPendingAsync(Ct));
        Assert.Equal(incident, pending.IncidentId);
        Assert.Equal(ConfirmationStatus.Pending, pending.Status);
    }

    [Fact]
    public async Task SetStatus_RemovesItFromPending()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new PendingConfirmationRepository(temp.Db, new ManualTimeProvider());
        var incident = Guid.NewGuid();
        await repo.AddAsync(incident, Ct);

        Assert.True(await repo.SetStatusAsync(incident, ConfirmationStatus.Approved, Ct));

        Assert.Empty(await repo.ListPendingAsync(Ct));
    }

    [Fact]
    public async Task SetStatus_UnknownIncident_ReturnsFalse_AndInvalidStatusThrows()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new PendingConfirmationRepository(temp.Db, new ManualTimeProvider());

        Assert.False(await repo.SetStatusAsync(Guid.NewGuid(), ConfirmationStatus.Refused, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => repo.SetStatusAsync(Guid.NewGuid(), "peut-être", Ct));
    }
}