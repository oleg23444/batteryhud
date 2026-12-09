using BatteryHud.Core;

public class MergerTests
{
    private const string Dev = @"BTHENUM\DEV_5818624C99BC\7&ABC256E&0&BLUETOOTHDEVICE_5818624C99BC";
    private const string Hfp = @"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_HCIBYPASS_VID&0002054C_PID&0DF0\7&ABC256E&0&5818624C99BC_C00000000";

    [Fact] public void Address_FromBothKindsOfNode()
    {
        Assert.Equal("5818624C99BC", PnpMerger.Address(Dev));
        Assert.Equal("5818624C99BC", PnpMerger.Address(Hfp));
        Assert.Null(PnpMerger.Address(@"HID\VID_1D57&PID_FA60&MI_01\7&2B4F4E1A&0&0000"));
    }

    [Fact] public void Connected_ComesFromDeviceNode_NotFromProfileNode()
    {
        var r = Assert.Single(PnpMerger.Merge(new[]
        {
            new PnpNode(Dev, "WH-1000XM5", null, true),
            new PnpNode(Hfp, "WH-1000XM5 Hands-Free AG", 50, false),
        }));
        Assert.Equal("WH-1000XM5", r.Name);
        Assert.Equal(50, r.Percent);
        Assert.True(r.Connected);
    }

    [Fact] public void SwitchedOff_HasNoLivePercent()
    {
        var r = Assert.Single(PnpMerger.Merge(new[]
        {
            new PnpNode(Dev, "WH-1000XM5", null, false),
            new PnpNode(Hfp, "WH-1000XM5 Hands-Free AG", 50, false),
        }));
        Assert.False(r.Connected);
        Assert.Null(r.Percent);
    }

    [Fact] public void NodesWithoutBattery_AreNotDevices_AndPlainHidIsConnected()
    {
        Assert.Empty(PnpMerger.Merge(new[] { new PnpNode(Dev, "AirPods", null, true) }));
        var r = Assert.Single(PnpMerger.Merge(new[] { new PnpNode(@"HID\X\1", "Keyboard", 80, null), new PnpNode(@"HID\X\2", "Keyboard", 80, null) }));
        Assert.True(r.Connected);
    }
}

public class IconKindTests
{
    [Theory]
    [InlineData("Attack Shark X11", "mouse")]
    [InlineData("WH-1000XM5", "headphones")]
    [InlineData("AirPods Pro", "earbuds")]
    [InlineData("Ноутбук", "laptop")]
    [InlineData("Wireless Keyboard", "keyboard")]
    [InlineData("Щось", "battery")]
    public void Guess(string name, string kind) => Assert.Equal(kind, DeviceIcons.Guess(name));

    [Fact] public void OldEmoji_BecomeKinds_OwnEmojiStays()
    {
        Assert.Equal("mouse", DeviceIcons.FromOldEmoji("🖱️"));
        Assert.Equal("🐱", DeviceIcons.FromOldEmoji("🐱"));
        Assert.Null(DeviceIcons.FromOldEmoji(null));
    }
}

public class ViewTests
{
    private static readonly DateTime T = new(2026, 12, 8, 12, 0, 0);

    [Fact] public void OrderCustomNameHiddenAndCharging()
    {
        var cfg = new AppConfig();
        cfg.Devices["B"] = new DeviceSetting { Order = 1, CustomName = "Перший" };
        cfg.Devices["A"] = new DeviceSetting { Order = 2 };
        cfg.Devices["C"] = new DeviceSetting { Hidden = true };
        var v = DeviceViews.Build(cfg, new[] { new DeviceReading("1", "A", 10, true, true), new DeviceReading("2", "B", 40, true) }, T);
        Assert.Equal(new[] { "Перший", "A" }, v.Select(x => x.Title));
        Assert.Equal(Level.Mid, v[0].Level);
        Assert.Equal(Level.Low, v[1].Level);
        Assert.True(v[1].Charging);
    }

    [Fact] public void Disconnected_KeepsLastPercent_Greyed()
    {
        var cfg = new AppConfig();
        cfg.Devices["Mouse"] = new DeviceSetting { LastPercent = 30 };
        var v = Assert.Single(DeviceViews.Build(cfg, Array.Empty<DeviceReading>(), T));
        Assert.Equal((30, false, Level.Unknown), (v.Percent!.Value, v.Connected, v.Level));
        cfg.ShowDisconnected = false;
        Assert.Empty(DeviceViews.Build(cfg, Array.Empty<DeviceReading>(), T));
    }

    [Fact] public void LowNotifier_TellsOnce_UntilRecharged()
    {
        var n = new LowNotifier();
        DeviceView V(int p, bool charging = false) => new("m", "Миша", "mouse", p, true, charging, Level.Good);
        Assert.Single(n.Check(new[] { V(18) }, 20));
        Assert.Empty(n.Check(new[] { V(15) }, 20));
        Assert.Empty(n.Check(new[] { V(22) }, 20));   // дрібне коливання не скидає
        Assert.Empty(n.Check(new[] { V(19) }, 20));
        Assert.Empty(n.Check(new[] { V(60) }, 20));
        Assert.Single(n.Check(new[] { V(20) }, 20));
        Assert.Empty(new LowNotifier().Check(new[] { V(5, charging: true) }, 20));
    }
}

public class SettingsTests
{
    private static string Temp() => Path.Combine(Path.GetTempPath(), "bh-" + Guid.NewGuid() + ".json");

    [Fact] public void OldConfig_IsMigrated()
    {
        var path = Temp();
        File.WriteAllText(path, """{"OverlayVisible":false,"Corner":0,"CustomX":5,"CustomY":7,"LowPercent":15,"Devices":{"Mouse":{"CustomName":"Миш","CustomIcon":"🖱️","LastPercent":40}}}""");
        try
        {
            var c = new ConfigStore(path).Load();
            Assert.False(c.Overlay.Enabled);
            Assert.Equal(Corner.TopLeft, c.Overlay.Corner);
            Assert.Equal(5, c.Overlay.X);
            Assert.Equal(15, c.LowPercent);
            Assert.Equal("Миш", c.Devices["mouse"].CustomName);
            Assert.Equal("mouse", c.Devices["mouse"].CustomIcon);
        }
        finally { File.Delete(path); }
    }

    [Fact] public void RoundTrip_ClampsValues()
    {
        var path = Temp();
        try
        {
            var c = new AppConfig();
            c.Widget.UseStyle("tiles");
            c.Widget.Scale = 99;
            c.Overlay.Style = "нема такого";
            var store = new ConfigStore(path);
            store.Save(c);
            var l = store.Load();
            Assert.Equal("tiles", l.Widget.Style);
            Assert.Equal(3, l.Widget.Scale);
            Assert.Equal("mini", l.Overlay.Style);
        }
        finally { File.Delete(path); }
    }

    [Fact] public void StyleDefaults_NamesHiddenInMini_ShownInCard()
    {
        var s = new Surface();
        s.UseStyle("card");
        Assert.True(s.ShowNames);
        s.UseStyle("mini");
        Assert.False(s.ShowNames);
    }

    [Fact] public void CorruptFile_GivesDefaults()
    {
        var path = Temp();
        File.WriteAllText(path, "{{{");
        try { Assert.True(new ConfigStore(path).Load().Overlay.Enabled); } finally { File.Delete(path); }
    }
}

public class SharkTests
{
    [Fact] public void FramesAndFilter()
    {
        Assert.Equal(73, AttackShark.Parse(new byte[] { 0x03, 0x55, 0x40, 0x01, 73 }));
        Assert.Equal(90, AttackShark.Parse(new byte[] { 0x03, 0x10, 0x40, 0x01, 9 }));
        Assert.Null(AttackShark.Parse(new byte[] { 0x03, 0x55, 0x01, 0, 0 }));
        var f = new AttackShark.Filter();
        Assert.Null(f.Add(new byte[] { 0x03, 0x55, 0x40, 0x01, 100 }));
        Assert.Equal(100, f.Add(new byte[] { 0x03, 0x55, 0x40, 0x01, 100 }));
    }

    [Fact] public void ReportFile_UsesFirstWritableFolder()
    {
        var root = Directory.CreateTempSubdirectory("bh-").FullName;
        try { Assert.Equal(Path.Combine(root, ReportFile.Name), ReportFile.Save("x", "", root)); }
        finally { Directory.Delete(root, true); }
    }
}
