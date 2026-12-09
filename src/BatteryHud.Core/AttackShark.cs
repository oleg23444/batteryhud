namespace BatteryHud.Core;

/// <summary>
/// Attack Shark X11 (приймач 2.4 ГГц, VID 1D57 PID FA60): приймач сам приблизно раз на 2 с шле
/// 03 &lt;модель&gt; &lt;40|41&gt; &lt;стан&gt; &lt;відсоток&gt;. Windows цей заряд не бачить.
/// </summary>
public static class AttackShark
{
    public const string Name = "Attack Shark X11";

    public static int? Parse(ReadOnlySpan<byte> f)
    {
        if (f.Length > 5 && f[0] == 0) f = f[1..];
        if (f.Length < 5 || f[0] != 0x03 || f[2] is not (0x40 or 0x41) || f[4] > 100) return null;
        return f[1] == 0x10 && f[4] <= 10 ? f[4] * 10 : f[4];
    }

    /// <summary>Одинокі 100% одразу після з'єднання бувають хибними — чекаємо другий такий пакет.</summary>
    public sealed class Filter
    {
        private bool _seen100;

        public int? Add(ReadOnlySpan<byte> frame)
        {
            var p = Parse(frame);
            if (p != 100) return p;
            if (_seen100) return 100;
            _seen100 = true;
            return null;
        }
    }
}
