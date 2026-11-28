using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Service;
using JArvIs.Service.Workers;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Service;

public class EventDispatcherTests
{
    private static EventDispatcher CreateDispatcher(
        EventBus bus, ServiceStatus status, IModuleSwitch modules, params IDetector[] detectors) =>
        new(bus, new RecentEvents(), detectors, modules, status, NullLogger<EventDispatcher>.Instance);

    private static async Task<Finding> ReadFindingAsync(EventBus bus)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        return await bus.Findings.Reader.ReadAsync(cts.Token);
    }

    [Fact]
    public async Task SensorEvent_ReachesDetector_AndFindingArrivesOnBus()
    {
        var bus = new EventBus();
        var status = new ServiceStatus();
        var sensor = new FakeSensor();
        using var dispatcher = CreateDispatcher(bus, status, new FakeModuleSwitch(), new FakeDetector());
        using var sensorHost = new SensorHost(
            new ISensor[] { sensor }, bus, new FakeModuleSwitch(), NullLogger<SensorHost>.Instance);

        await dispatcher.StartAsync(CancellationToken.None);
        await sensorHost.StartAsync(CancellationToken.None);
        var finding = await ReadFindingAsync(bus);
        await sensorHost.StopAsync(CancellationToken.None);
        await dispatcher.StopAsync(CancellationToken.None);

        Assert.Equal("D01-FAKE", finding.RuleId);
        Assert.Equal(sensor.PublishedId, finding.EventId);
        Assert.Equal(1, status.EventsProcessed);
    }

    [Fact]
    public async Task ThrowingDetector_DoesNotBlockTheOthers()
    {
        var bus = new EventBus();
        using var dispatcher = CreateDispatcher(
            bus, new ServiceStatus(), new FakeModuleSwitch(), new ThrowingDetector(), new FakeDetector());

        await dispatcher.StartAsync(CancellationToken.None);
        await bus.PublishAsync(TestEvents.New(), CancellationToken.None);
        var finding = await ReadFindingAsync(bus);
        await dispatcher.StopAsync(CancellationToken.None);

        Assert.Equal("D01-FAKE", finding.RuleId);
    }

    [Fact]
    public async Task DetectorOfDisabledModule_IsNotCalled()
    {
        var bus = new EventBus();
        var disabled = new FakeDetector("D99");
        var enabled = new FakeDetector("D01");
        using var dispatcher = CreateDispatcher(
            bus, new ServiceStatus(), new FakeModuleSwitch("D99"), disabled, enabled);

        await dispatcher.StartAsync(CancellationToken.None);
        await bus.PublishAsync(TestEvents.New(), CancellationToken.None);
        await ReadFindingAsync(bus);
        await dispatcher.StopAsync(CancellationToken.None);

        Assert.Equal(0, disabled.AnalyzeCalls);
        Assert.Equal(1, enabled.AnalyzeCalls);
    }
}