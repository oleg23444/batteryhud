using System.Text.RegularExpressions;

namespace BatteryHud.Core;

/// <summary>
/// AirPods не віддають заряд Windows, зате розсилають його в Bluetooth-оголошенні Apple (компанія 0x004C):
/// 07 19 ?? модель(2) прапорці заряд-навушників заряд-кейса+зарядка …
/// Рівні йдуть кроком 10%.
/// </summary>
public sealed record AirPodsAdvert(int Model, int? Left, int? Right, int? Case, bool LeftCharging, bool RightCharging, bool CaseCharging)
{
    public const ushort AppleCompanyId = 0x004C;

    /// <summary>Найменший із відомих навушників.</summary>
    public int? Buds => Left is int l && Right is int r ? Math.Min(l, r) : Left ?? Right;

    public static AirPodsAdvert? Parse(ReadOnlySpan<byte> d)
    {
        if (d.Length != 27 || d[0] != 0x07 || d[1] != 0x19) return null;
        static int? Level(int nibble) => nibble <= 10 ? nibble * 10 : null;
        var leftSends = (d[5] & 0x20) != 0;
        int own = d[6] & 0x0F, other = d[6] >> 4;
        bool ownCharging = (d[7] & 0x10) != 0, otherCharging = (d[7] & 0x20) != 0;
        return new AirPodsAdvert(
            d[3] | d[4] << 8,
            Level(leftSends ? own : other), Level(leftSends ? other : own), Level(d[7] & 0x0F),
            leftSends ? ownCharging : otherCharging, leftSends ? otherCharging : ownCharging, (d[7] & 0x40) != 0);
    }

    private static readonly Regex Apple = new(@"VID&0001004C_PID&([0-9A-F]{4})", RegexOptions.IgnoreCase);

    /// <summary>Код моделі Apple з ID вузла Windows — щоб не підхопити чужі навушники поруч.</summary>
    public static int? ProductId(string nodeId) =>
        Apple.Match(nodeId) is { Success: true } m ? Convert.ToInt32(m.Groups[1].Value, 16) : null;
}

/// <summary>Прогноз «скільки залишилось» за тим, як падав заряд останнім часом.</summary>
public sealed class DrainEstimator
{
    private readonly Dictionary<string, List<(DateTime At, int Percent)>> _data = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string key, int percent, bool charging, DateTime now)
    {
        if (!_data.TryGetValue(key, out var list)) _data[key] = list = new();
        // Зарядили, підключили або була довга перерва — рахуємо заново.
        if (charging || list.Count > 0 && (percent > list[^1].Percent + 2 || now - list[^1].At > TimeSpan.FromHours(2))) list.Clear();
        if (charging) return;
        list.Add((now, percent));
        list.RemoveAll(s => now - s.At > TimeSpan.FromHours(12));
    }

    public double? HoursLeft(string key)
    {
        if (!_data.TryGetValue(key, out var list) || list.Count < 2) return null;
        var drop = list[0].Percent - list[^1].Percent;
        var hours = (list[^1].At - list[0].At).TotalHours;
        if (drop < 3 || hours < 1.0 / 3) return null;
        return list[^1].Percent / (drop / hours);
    }

    public static string Describe(double? hours) => hours switch
    {
        null => "",
        < 1 => $"≈ {Math.Max(5, Math.Round(hours.Value * 60 / 5) * 5):0} хв",
        < 48 => $"≈ {Math.Round(hours.Value):0} год",
        _ => $"≈ {Math.Round(hours.Value / 24):0} дн"
    };
}
