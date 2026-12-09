using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using BatteryHud.Core;
using Windows.Devices.Bluetooth.Advertisement;

namespace BatteryHud.App;

/// <summary>Слухає Bluetooth-оголошення AirPods — тільки коли спарені AirPods саме підключені.</summary>
public static class AirPodsReader
{
    private const int ListenMs = 5000, MinSignal = -80;

    public static async Task<(List<DeviceReading> Readings, string Log)> ReadAsync(IReadOnlyList<PnpNode> nodes)
    {
        var result = new List<DeviceReading>();
        foreach (var node in nodes)
        {
            if (AirPodsAdvert.ProductId(node.Id) is not int model || PnpMerger.Address(node.Id) is not { } address) continue;
            var main = nodes.FirstOrDefault(n => n.Id.Contains(@"\DEV_" + address, StringComparison.OrdinalIgnoreCase));
            if (main?.Connected != true) continue;

            var (advert, log) = await ListenAsync(model).ConfigureAwait(false);
            var name = PnpMerger.CleanName(main.Name);
            // Нічого не почули — пристрій усе одно підключений, покажемо останній відомий заряд.
            result.Add(new DeviceReading(address, name, advert?.Buds, true,
                advert is { LeftCharging: true, RightCharging: true }));
            if (advert?.Case is int box) result.Add(new DeviceReading(address + "-case", "Кейс AirPods", box, true, advert.CaseCharging));
            return (result, log);
        }
        return (result, "Підключених AirPods немає");
    }

    private static async Task<(AirPodsAdvert? Advert, string Log)> ListenAsync(int model)
    {
        AirPodsAdvert? best = null;
        var signal = short.MinValue;
        var log = new StringBuilder($"шукаю модель {model:X4}");
        var gate = new object();
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Passive };
        watcher.Received += (_, e) =>
        {
            foreach (var data in e.Advertisement.ManufacturerData)
            {
                if (data.CompanyId != AirPodsAdvert.AppleCompanyId) continue;
                var bytes = data.Data.ToArray();
                if (AirPodsAdvert.Parse(bytes) is not { } advert) continue;
                lock (gate)
                {
                    // Далі 11-го байта йдуть зашифровані дані — у звіт не пишемо.
                    if (log.Length < 1500) log.Append($"\n  {e.RawSignalStrengthInDBm} дБм {Convert.ToHexString(bytes, 0, 11)}");
                    if (advert.Model != model || e.RawSignalStrengthInDBm < MinSignal || e.RawSignalStrengthInDBm < signal) continue;
                    signal = e.RawSignalStrengthInDBm;
                    best = advert;
                }
            }
        };
        try
        {
            watcher.Start();
            await Task.Delay(ListenMs).ConfigureAwait(false);
            watcher.Stop();
        }
        catch (Exception ex) { log.Append("\nПомилка: " + ex.Message); }
        lock (gate) return (best, log.ToString());
    }
}
