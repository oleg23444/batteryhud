using System.Diagnostics;
using System.Text;
using BatteryHud.Core;

namespace BatteryHud.App;

/// <summary>Збирає заряд: Bluetooth/HID-пристрої через PnP-властивість Windows + батарея ноутбука.</summary>
public sealed class Scanner
{
    // {104EA319-…} 2 — «рівень заряду» Bluetooth/HID-пристрою (те саме, що показує Параметри Windows).
    // {83DA6326-…} 15 — «підключено».
    private const string Script = @"
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$ErrorActionPreference='SilentlyContinue'
$bat='{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2'
$con='{83DA6326-97A6-4088-9453-A1923F573B29} 15'
$devs = @(Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -match '^(BTHENUM|BTHLE|BTH|HID|USB)\\' })
$names = @{}; foreach ($d in $devs) { $names[$d.InstanceId] = $d.FriendlyName }
$ids = @($devs | ForEach-Object { $_.InstanceId })
$out=@()
if ($ids.Count -gt 0) {
  $bs = @(Get-PnpDeviceProperty -InstanceId $ids -KeyName $bat | Where-Object { $_.Data -ne $null -and $_.Type -ne 'Empty' })
  $cs = @{}; foreach ($c in @(Get-PnpDeviceProperty -InstanceId $ids -KeyName $con)) { if ($c.Data -ne $null) { $cs[$c.InstanceId] = [bool]$c.Data } }
  foreach ($b in $bs) {
    $conn = $true; if ($cs.ContainsKey($b.InstanceId)) { $conn = $cs[$b.InstanceId] }
    $out += [pscustomobject]@{ id=$b.InstanceId; name=$names[$b.InstanceId]; pct=[int]$b.Data; conn=$conn }
  }
}
ConvertTo-Json -InputObject @($out) -Compress
";

    public string LastRaw { get; private set; } = "";
    public string LastError { get; private set; } = "";

    public async Task<List<DeviceReading>> ScanAsync()
    {
        var list = new List<DeviceReading>();
        try
        {
            var raw = await Task.Run(() => RunPowerShell()).ConfigureAwait(false);
            LastRaw = raw;
            list.AddRange(BatteryParser.Parse(raw));
            LastError = "";
        }
        catch (Exception ex) { LastError = ex.Message; }

        try
        {
            var ps = System.Windows.Forms.SystemInformation.PowerStatus;
            if (ps.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.NoSystemBattery
                && ps.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.Unknown
                && ps.BatteryLifePercent is >= 0f and <= 1f)
                list.Add(new DeviceReading("laptop", "Ноутбук", (int)Math.Round(ps.BatteryLifePercent * 100), true));
        }
        catch { }
        return list;
    }

    // Для діагностики: усі «мишоподібні» та HID-пристрої з виробником і VID/PID, щоб зрозуміти, чому заряд не видно.
    private const string DiagScript = @"
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$ErrorActionPreference='SilentlyContinue'
Get-PnpDevice -PresentOnly | Where-Object { $_.Class -in 'Mouse','HIDClass','Bluetooth','Keyboard' -or $_.FriendlyName -match 'mouse|миш|receiver|dongle|wireless' } |
  Sort-Object Class, FriendlyName | ForEach-Object { '{0} | {1} | {2} | {3}' -f $_.Class, $_.FriendlyName, $_.Manufacturer, $_.InstanceId }
";

    public async Task<string> DiagnoseAsync()
    {
        try { return await Task.Run(() => RunPowerShell(DiagScript)).ConfigureAwait(false); }
        catch (Exception ex) { return "Помилка: " + ex.Message; }
    }

    private static string RunPowerShell(string script = Script)
    {
        var enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {enc}")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Не вдалося запустити PowerShell");
        var outTask = p.StandardOutput.ReadToEndAsync();
        if (!p.WaitForExit(60_000)) { try { p.Kill(true); } catch { } throw new TimeoutException("PowerShell не відповів за 60 с"); }
        return outTask.GetAwaiter().GetResult().Trim();
    }
}
