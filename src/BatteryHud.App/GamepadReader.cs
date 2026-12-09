using BatteryHud.Core;
using Windows.Gaming.Input;

namespace BatteryHud.App;

/// <summary>Заряд геймпадів Xbox та сумісних: Windows віддає його через Gaming.Input. Дротові геймпади (без батареї) пропускаємо.</summary>
public static class GamepadReader
{
    public static (List<DeviceReading> Readings, string Log) Read()
    {
        var result = new List<DeviceReading>();
        try
        {
            var pads = Gamepad.Gamepads;
            var log = $"геймпадів: {pads.Count}";
            for (var i = 0; i < pads.Count; i++)
            {
                var report = pads[i].TryGetBatteryReport();
                if (report is null) { log += $"\n  №{i + 1}: звіту немає"; continue; }
                log += $"\n  №{i + 1}: {report.Status}, {report.RemainingCapacityInMilliwattHours}/{report.FullChargeCapacityInMilliwattHours}";
                if (report.Status == Windows.System.Power.BatteryStatus.NotPresent) continue;
                if (report.RemainingCapacityInMilliwattHours is not int left || report.FullChargeCapacityInMilliwattHours is not int full || full <= 0) continue;
                var name = pads.Count == 1 ? "Геймпад" : $"Геймпад {i + 1}";
                result.Add(new DeviceReading(name, name, Math.Clamp((int)Math.Round(left * 100.0 / full), 0, 100), true, report.Status == Windows.System.Power.BatteryStatus.Charging));
            }
            return (result, log);
        }
        catch (Exception ex) { return (result, "Помилка: " + ex.Message); }
    }
}
