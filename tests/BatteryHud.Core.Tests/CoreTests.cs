using BatteryHud.Core;

public class ParserTests
{
    [Fact] public void EmptyAndGarbage_GiveEmpty()
    {
        Assert.Empty(BatteryParser.Parse(null));
        Assert.Empty(BatteryParser.Parse(""));
        Assert.Empty(BatteryParser.Parse("not json"));
    }

    [Fact] public void SingleObject_IsAccepted()
    {
        var r = BatteryParser.Parse("{\"id\":\"A\",\"name\":\"AirPods\",\"pct\":80,\"conn\":true}");
        var d = Assert.Single(r);
        Assert.Equal(80, d.Percent);
        Assert.True(d.Connected);
    }

    [Fact] public void DuplicatesByName_AreMerged_AndPercentFromConnectedNode()
    {
        var r = BatteryParser.Parse("[{\"id\":\"1\",\"name\":\"WH-1000XM4\",\"pct\":50,\"conn\":false},{\"id\":\"2\",\"name\":\"wh-1000xm4\",\"pct\":70,\"conn\":true}]");
        var d = Assert.Single(r);
        Assert.Equal(70, d.Percent);
        Assert.True(d.Connected);
    }

    [Fact] public void OutOfRangeAndMissingPercent_BecomeNull()
    {
        var r = BatteryParser.Parse("[{\"name\":\"A\",\"pct\":150},{\"name\":\"B\"}]");
        Assert.All(r, d => Assert.Null(d.Percent));
    }

    [Fact] public void DisconnectedDevice_HasNoLivePercent()
    {
        var d = Assert.Single(BatteryParser.Parse("[{\"name\":\"A\",\"pct\":40,\"conn\":false}]"));
        Assert.False(d.Connected);
        Assert.Null(d.Percent);
    }
}

public class NameTests
{
    [Theory]
    [InlineData("AirPods Pro Hands-Free AG Audio", "AirPods Pro")]
    [InlineData("WH-1000XM4 Stereo", "WH-1000XM4")]
    [InlineData("  Mouse ", "Mouse")]
    [InlineData("   ", null)]
    public void Clean(string input, string? expected) => Assert.Equal(expected, BatteryParser.CleanName(input));
}

public class IconTests
{
    [Theory]
    [InlineData("Oleg's AirPods Pro", "🎧")]
    [InlineData("WH-1000XM5", "🎧")]
    [InlineData("Logitech Mouse", "🖱️")]
    [InlineData("Wireless Keyboard", "⌨️")]
    [InlineData("Xbox Controller", "🎮")]
    [InlineData("Щось", "🔋")]
    public void Guess(string name, string icon) => Assert.Equal(icon, IconGuesser.Guess(name));
}

public class OverlayTests
{
    private static readonly DateTime T = new(2026, 12, 6, 12, 0, 0);

    [Fact] public void LevelThresholds()
    {
        Assert.Equal(Level.Unknown, OverlayModel.LevelOf(null, 20));
        Assert.Equal(Level.Low, OverlayModel.LevelOf(20, 20));
        Assert.Equal(Level.Mid, OverlayModel.LevelOf(21, 20));
        Assert.Equal(Level.Good, OverlayModel.LevelOf(51, 20));
    }

    [Fact] public void CustomNameAndIcon_AreUsed_AndLastPercentRemembered()
    {
        var cfg = new AppConfig();
        cfg.Devices["AirPods"] = new DeviceSetting { CustomName = "Мої аірподси", CustomIcon = "🎵" };
        var v = Assert.Single(OverlayModel.Build(cfg, new[] { new DeviceReading("1", "AirPods", 64, true) }, T));
        Assert.Equal("Мої аірподси", v.Title);
        Assert.Equal("🎵", v.Icon);
        Assert.Equal(64, cfg.Devices["AirPods"].LastPercent);
    }

    [Fact] public void Disconnected_ShowsLastPercent_ButNoLevel_AndCanBeHiddenByConfig()
    {
        var cfg = new AppConfig();
        cfg.Devices["Mouse"] = new DeviceSetting { LastPercent = 30 };
        var v = Assert.Single(OverlayModel.Build(cfg, Array.Empty<DeviceReading>(), T));
        Assert.False(v.Connected);
        Assert.Equal(30, v.Percent);
        Assert.Equal(Level.Unknown, v.Level);
        cfg.ShowDisconnected = false;
        Assert.Empty(OverlayModel.Build(cfg, Array.Empty<DeviceReading>(), T));
    }

    [Fact] public void HiddenDevice_IsSkipped()
    {
        var cfg = new AppConfig();
        cfg.Devices["X"] = new DeviceSetting { Hidden = true };
        Assert.Empty(OverlayModel.Build(cfg, new[] { new DeviceReading("1", "X", 50, true) }, T));
    }

    [Fact] public void ConnectedDevicesGoFirst()
    {
        var cfg = new AppConfig();
        cfg.Devices["A"] = new DeviceSetting { LastPercent = 10 };
        var list = OverlayModel.Build(cfg, new[] { new DeviceReading("1", "B", 50, true) }, T);
        Assert.Equal(new[] { "B", "A" }, list.Select(v => v.Key));
    }
}

public class ConfigTests
{
    [Fact] public void RoundTrip_AndNormalize()
    {
        var path = Path.Combine(Path.GetTempPath(), "bh-" + Guid.NewGuid() + ".json");
        try
        {
            var store = new ConfigStore(path);
            var c = new AppConfig { Scale = 99, LowPercent = 0, Corner = Corner.TopLeft };
            c.Devices["AirPods"] = new DeviceSetting { CustomName = "Я" };
            store.Save(c);
            var l = store.Load();
            Assert.Equal(2.5, l.Scale);
            Assert.Equal(1, l.LowPercent);
            Assert.Equal(Corner.TopLeft, l.Corner);
            Assert.Equal("Я", l.Devices["airpods"].CustomName);
        }
        finally { File.Delete(path); }
    }

    [Fact] public void CorruptFile_GivesDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), "bh-" + Guid.NewGuid() + ".json");
        File.WriteAllText(path, "{{{");
        try { Assert.True(new ConfigStore(path).Load().OverlayVisible); } finally { File.Delete(path); }
    }
}
