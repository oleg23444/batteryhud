using System.Text;
using BatteryHud.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace BatteryHud.App;

/// <summary>
/// Запасний шлях для Bluetooth LE: багато мишей, клавіатур і трекерів віддають заряд стандартною службою «Battery» (0x180F),
/// але Windows не завжди переносить його у властивості пристрою. Питаємо тільки те, чого ще немає в списку.
/// </summary>
public static class GattBattery
{
    private const int PerDeviceMs = 6000;

    public static async Task<(List<DeviceReading> Readings, string Log)> ReadAsync(IReadOnlyList<DeviceReading> known)
    {
        var result = new List<DeviceReading>();
        var log = new StringBuilder();
        try
        {
            var selector = GattDeviceService.GetDeviceSelectorFromUuid(GattServiceUuids.Battery);
            var found = await DeviceInformation.FindAllAsync(selector).AsTask().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            log.Append($"служб «Battery» знайдено: {found.Count}");
            var jobs = new List<Task<DeviceReading?>>();
            foreach (var info in found)
            {
                var name = PnpMerger.CleanName(info.Name);
                if (name.Length == 0 || known.Any(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && k.Percent is not null)) continue;
                jobs.Add(ReadOne(info, name, log));
            }
            foreach (var r in await Task.WhenAll(jobs).ConfigureAwait(false))
                if (r is not null && result.All(x => !x.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase))) result.Add(r);
        }
        catch (Exception ex) { log.Append("\nПомилка: " + ex.Message); }
        return (result, log.ToString());
    }

    private static async Task<DeviceReading?> ReadOne(DeviceInformation info, string name, StringBuilder log)
    {
        try
        {
            using var cts = new CancellationTokenSource(PerDeviceMs);
            var service = await GattDeviceService.FromIdAsync(info.Id).AsTask(cts.Token).ConfigureAwait(false);
            if (service is null) return null;
            using (service)
            {
                var chars = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Uncached).AsTask(cts.Token).ConfigureAwait(false);
                if (chars.Status != GattCommunicationStatus.Success || chars.Characteristics.Count == 0) { Note(log, $"{name}: {chars.Status}"); return null; }
                var value = await chars.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(cts.Token).ConfigureAwait(false);
                if (value.Status != GattCommunicationStatus.Success) { Note(log, $"{name}: {value.Status}"); return null; }
                var percent = DataReader.FromBuffer(value.Value).ReadByte();
                Note(log, $"{name}: {percent}%");
                return percent <= 100 ? new DeviceReading(name, name, percent, true) : null;
            }
        }
        catch (Exception ex) { Note(log, $"{name}: {ex.GetType().Name}"); return null; }
    }

    private static void Note(StringBuilder log, string line) { lock (log) log.Append("\n  " + Feedback.Redact(line)); }
}
