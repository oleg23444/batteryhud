using BatteryHud.Core;

public class AirPodsTests
{
    private static byte[] Packet(byte flags, byte buds, byte caseAndCharging, byte model = 0x24)
    {
        var p = new byte[27];
        p[0] = 0x07; p[1] = 0x19; p[3] = model; p[4] = 0x20;
        p[5] = flags; p[6] = buds; p[7] = caseAndCharging;
        return p;
    }

    [Fact] public void LeftBroadcaster_LowNibbleIsLeft()
    {
        var a = AirPodsAdvert.Parse(Packet(0x20, 0x98, 0x15))!;
        Assert.Equal(0x2024, a.Model);
        Assert.Equal((80, 90, 50), (a.Left!.Value, a.Right!.Value, a.Case!.Value));
        Assert.True(a.LeftCharging);
        Assert.False(a.RightCharging);
        Assert.Equal(80, a.Buds);
    }

    [Fact] public void RightBroadcaster_SwapsSides_AndFifteenMeansUnknown()
    {
        var a = AirPodsAdvert.Parse(Packet(0x00, 0xF7, 0x0F))!;
        Assert.Equal(70, a.Right);
        Assert.Null(a.Left);
        Assert.Null(a.Case);
        Assert.Equal(70, a.Buds);
    }

    [Fact] public void OtherAppleMessages_AreIgnored()
    {
        Assert.Null(AirPodsAdvert.Parse(new byte[] { 0x10, 0x05, 1, 2, 3 }));
        Assert.Null(AirPodsAdvert.Parse(new byte[27]));
    }

    [Fact] public void ProductId_FromWindowsNode_AndFindMySuffixRemoved()
    {
        Assert.Equal(0x2024, AirPodsAdvert.ProductId(@"BTHENUM\{0000110B-0000-1000-8000-00805F9B34FB}_VID&0001004C_PID&2024\7&ABC256E&0&EC7379526185_C00000000"));
        Assert.Null(AirPodsAdvert.ProductId(@"BTHENUM\{x}_VID&0002054C_PID&0DF0\1"));
        Assert.Equal("AirPods Pro (Oleg)", PnpMerger.CleanName("AirPods Pro (Oleg) - Find My"));
    }
}

public class DrainTests
{
    private static readonly DateTime T = new(2026, 12, 8, 10, 0, 0);

    private static void Feed(DrainEstimator e, int minutes, int pct, bool charging = false) =>
        e.Add("m", pct, charging, T.AddMinutes(minutes));

    [Fact] public void SteadyDrain_GivesHoursLeft()
    {
        var e = new DrainEstimator();
        for (var m = 0; m <= 60; m += 6) Feed(e, m, 80 - m / 6);   // 10% за годину
        Assert.Equal(7.0, e.HoursLeft("m")!.Value, 1);
        Assert.Equal("≈ 7 год", DrainEstimator.Describe(e.HoursLeft("m")));
    }

    [Fact] public void TooLittleData_ChargingOrLongPause_GiveNothing()
    {
        var e = new DrainEstimator();
        Feed(e, 0, 80); Feed(e, 5, 70);
        Assert.Null(e.HoursLeft("m"));          // замало часу
        Feed(e, 30, 60);
        Assert.NotNull(e.HoursLeft("m"));
        Feed(e, 40, 65, charging: true);
        Assert.Null(e.HoursLeft("m"));
        Feed(e, 50, 64); Feed(e, 500, 40);      // ноутбук спав
        Assert.Null(e.HoursLeft("m"));
        Assert.Equal("", DrainEstimator.Describe(null));
    }
}

public class FullChargeTests
{
    [Fact] public void ToldOnce_UntilUnplugged()
    {
        var n = new LowNotifier();
        DeviceView V(int p, bool charging) => new("laptop", "Ноутбук", "laptop", p, true, charging, Level.Good);
        Assert.Empty(n.CheckFull(new[] { V(79, true) }, 80));
        Assert.Single(n.CheckFull(new[] { V(80, true) }, 80));
        Assert.Empty(n.CheckFull(new[] { V(90, true) }, 80));
        Assert.Empty(n.CheckFull(new[] { V(90, false) }, 80));
        Assert.Single(n.CheckFull(new[] { V(85, true) }, 80));
    }
}

public class UpgradeTests
{
    [Fact] public void Version2Config_OverlayBecomesDraggable_Once()
    {
        var path = Path.Combine(Path.GetTempPath(), "bh-" + Guid.NewGuid() + ".json");
        File.WriteAllText(path, """{"Version":2,"Overlay":{"ClickThrough":true,"Style":"mini"},"Devices":{}}""");
        try
        {
            var store = new ConfigStore(path);
            var c = store.Load();
            Assert.False(c.Overlay.ClickThrough);
            Assert.Equal(3, c.Version);
            c.Overlay.ClickThrough = true;          // увімкнув сам — більше не чіпаємо
            store.Save(c);
            Assert.True(store.Load().Overlay.ClickThrough);
            Assert.False(new AppConfig().Overlay.ClickThrough);
        }
        finally { File.Delete(path); }
    }
}

public class DisconnectedLookTests
{
    private static List<DeviceView> Build(bool show, bool dim)
    {
        var cfg = new AppConfig { ShowDisconnected = show, DimDisconnected = dim };
        cfg.Devices["Телефон"] = new DeviceSetting { LastPercent = 56 };
        var live = new List<DeviceReading> { new("Миша", "Миша", 70, true) };
        return DeviceViews.Build(cfg, live, DateTime.Now);
    }

    [Fact] public void Gray_mode_dims_only_the_inactive_device()
    {
        var v = Build(true, true);
        Assert.Contains(v, x => x.Key == "Телефон" && x.Dim && x.Percent == 56);
        Assert.DoesNotContain(v, x => x.Key == "Миша" && x.Dim);
    }
    [Fact] public void Same_mode_keeps_inactive_device_bright() => Assert.All(Build(true, false), x => Assert.False(x.Dim));
    [Fact] public void Hide_mode_drops_inactive_device() => Assert.DoesNotContain(Build(false, true), x => x.Key == "Телефон");
}
