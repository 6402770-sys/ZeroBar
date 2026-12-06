using Windows.System.Power;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>Batería y ahorro de energía por WinRT (<see cref="PowerManager"/>); sus eventos llegan en hilos del sistema.</summary>
public sealed class PowerStatusWatcher : StatusWatcher<PowerSnapshot>
{
    private EventHandler<object>? _handler;

    public PowerStatusWatcher(Action<Action> post) : base(post) { }

    protected override PowerSnapshot Fallback => PowerSnapshot.NoBattery;

    protected override void OnStart()
    {
        _handler = (_, _) => RequestRefresh();
        PowerManager.BatteryStatusChanged += _handler;
        PowerManager.RemainingChargePercentChanged += _handler;
        PowerManager.PowerSupplyStatusChanged += _handler;
        PowerManager.EnergySaverStatusChanged += _handler;
    }

    protected override void OnStop()
    {
        if (_handler is null) return;
        PowerManager.BatteryStatusChanged -= _handler;
        PowerManager.RemainingChargePercentChanged -= _handler;
        PowerManager.PowerSupplyStatusChanged -= _handler;
        PowerManager.EnergySaverStatusChanged -= _handler;
        _handler = null;
    }

    protected override PowerSnapshot Read()
    {
        BatteryStatus status = PowerManager.BatteryStatus;
        if (status == BatteryStatus.NotPresent) return PowerSnapshot.NoBattery;
        bool plugged = PowerManager.PowerSupplyStatus != PowerSupplyStatus.NotPresent;
        int? remaining = plugged ? null : PowerSnapshot.MinutesFrom(PowerManager.RemainingDischargeTime);
        return new PowerSnapshot(
            Present: true,
            Percent: Math.Clamp(PowerManager.RemainingChargePercent, 0, 100),
            Plugged: plugged,
            Charging: status == BatteryStatus.Charging,
            EnergySaver: PowerManager.EnergySaverStatus == EnergySaverStatus.On,
            RemainingMinutes: remaining);
    }
}
