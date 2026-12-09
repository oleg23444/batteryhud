using BatteryHud.Core;

public class FeedbackTests
{
    [Fact] public void Redact_HidesBluetoothAddressesAndUserName()
    {
        var r = Feedback.Redact(@"BTHENUM\DEV_AABBCCDDEEFF\x  AA:BB:CC:DD:EE:FF  C:\Users\Oleg\Desktop");
        Assert.DoesNotContain("AABBCCDDEEFF", r);
        Assert.DoesNotContain("AA:BB", r);
        Assert.DoesNotContain("Oleg", r);
        Assert.Contains("XXXXXXXXXXXX", r);
    }

    [Fact] public void Redact_KeepsVendorAndProduct() =>
        Assert.Equal(@"HID\VID_1D57&PID_FA60", Feedback.DeviceClass(@"HID\VID_1D57&PID_FA60\8&2D1F0C&0&0000"));

    [Fact] public void DeviceClass_DropsSerialAndMac() =>
        Assert.DoesNotContain("AABBCCDDEEFF", Feedback.DeviceClass(@"BTHENUM\DEV_AABBCCDDEEFF\7&1234"));

    [Fact] public void Url_StaysShortEvenForHugeReports()
    {
        var url = Feedback.NewIssueUrl("Помилка", Feedback.Intro("bug", "1.3.0", "Windows 11"), new string('ж', 50000), "bug");
        Assert.True(url.Length <= 7100, url.Length.ToString());
        Assert.StartsWith(UpdateCheck.RepoUrl + "/issues/new?", url);
        Assert.Contains("labels=bug", url);
    }

    [Fact] public void Url_ShortReportIsKeptWhole()
    {
        var url = Feedback.NewIssueUrl("Ідея", Feedback.Intro("idea", "1.3.0", "Windows 11"), "рядок", "enhancement");
        Assert.Contains(Uri.EscapeDataString("рядок"), url);
        Assert.DoesNotContain(Uri.EscapeDataString("скорочено"), url);
    }

    [Fact] public void AppThemes_UnknownFallsBackToNight()
    {
        var c = new AppConfig { AppTheme = "nope" };
        c.Normalize();
        Assert.Equal("night", c.AppTheme);
        Assert.Contains(Styles.AppThemes, t => t.Id == "ocean");
    }
}

public class UndetectedTests
{
    [Fact] public void ListsBluetoothDeviceWithoutBattery_HidesAddress()
    {
        var nodes = new[]
        {
            new PnpNode(@"BTHENUM\DEV_AABBCCDDEEFF\7&1&0&BLUETOOTHDEVICE_AABBCCDDEEFF", "Logi MX Keys", null, true),
            new PnpNode(@"BTHENUM\DEV_112233445566\7&2&0&BLUETOOTHDEVICE_112233445566", "Sony WH-1000XM5", 80, true),
            new PnpNode(@"USB\VID_8087&PID_0033\5&1", "Intel Bluetooth", null, true),
        };
        var found = Undetected.Find(nodes, Array.Empty<DeviceReading>());
        var one = Assert.Single(found);
        Assert.Contains("Logi MX Keys", one);
        Assert.DoesNotContain("AABBCCDDEEFF", one);
    }
}
