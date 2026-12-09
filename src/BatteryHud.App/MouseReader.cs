using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using BatteryHud.Core;
using Microsoft.Win32.SafeHandles;

namespace BatteryHud.App;

/// <summary>Слухає приймач Attack Shark напряму через HID. Нічого в мишу не пише, тільки читає.</summary>
public static class MouseReader
{
    private const string Match = "vid_1d57&pid_fa60";
    private const uint GENERIC_READ = 0x80000000, SHARE_RW = 3, OPEN_EXISTING = 3, FILE_FLAG_OVERLAPPED = 0x40000000;
    private const int ListenMs = 7000;

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_CAPS
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 10)] public ushort[] Counts;
    }

    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
    [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr data, out HIDP_CAPS caps);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_Interface_List_SizeW(out uint len, ref Guid guid, string? deviceId, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_Interface_ListW(ref Guid guid, string? deviceId, [Out] char[] buffer, uint len, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    /// <summary>null — приймача немає. Percent == null — приймач є, але миша мовчить (спить, вимкнена або на кабелі).</summary>
    public static async Task<(DeviceReading? Reading, string Log)> ReadAsync()
    {
        var log = new StringBuilder();
        var paths = HidPaths().Where(p => p.Contains(Match, StringComparison.OrdinalIgnoreCase)).ToList();
        if (paths.Count == 0) return (null, "Приймач 1D57:FA60 не знайдено");

        using var cts = new CancellationTokenSource(ListenMs);
        var listeners = new List<Task<(int? Percent, string Log)>>();
        foreach (var path in paths)
        {
            var caps = Caps(path);
            var label = path.Split('#').ElementAtOrDefault(1) ?? path;
            if (caps is not { } c) { log.AppendLine($"{label}: не вдалося прочитати опис"); continue; }
            log.AppendLine($"{label}: page={c.UsagePage:X4} usage={c.Usage:X4} вхід={c.InputReportByteLength}");
            // Клавіатурні/мишачі (01) і мультимедійні (0C) канали не чіпаємо.
            if (c.UsagePage is 0x01 or 0x0C || c.InputReportByteLength < 5) continue;
            listeners.Add(Listen(path, label, c.InputReportByteLength, cts));
        }

        int? percent = null;
        foreach (var (p, l) in await Task.WhenAll(listeners).ConfigureAwait(false))
        {
            percent ??= p;
            log.Append(l);
        }
        return (new DeviceReading("attackshark", AttackShark.Name, percent, percent is not null), log.ToString().TrimEnd());
    }

    private static async Task<(int?, string)> Listen(string path, string label, int length, CancellationTokenSource cts)
    {
        var log = new StringBuilder();
        try
        {
            var handle = CreateFileW(path, GENERIC_READ, SHARE_RW, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (handle.IsInvalid) return (null, $"{label}: не відкрився, код {Marshal.GetLastWin32Error()}\n");
            using var stream = new FileStream(handle, FileAccess.Read, 0, isAsync: true);
            var filter = new AttackShark.Filter();
            var buffer = new byte[length];
            while (true)
            {
                var n = await stream.ReadAsync(buffer, cts.Token).ConfigureAwait(false);
                if (n <= 0) break;
                log.AppendLine($"{label}: пакет {Convert.ToHexString(buffer, 0, Math.Min(n, 16))}");
                if (filter.Add(buffer.AsSpan(0, n)) is int p) { cts.Cancel(); return (p, log.ToString()); }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { log.AppendLine($"{label}: {ex.Message}"); }
        return (null, log.ToString());
    }

    private static IEnumerable<string> HidPaths()
    {
        HidD_GetHidGuid(out var guid);
        if (CM_Get_Device_Interface_List_SizeW(out var len, ref guid, null, 0) != 0 || len < 2) return Array.Empty<string>();
        var buffer = new char[len];
        if (CM_Get_Device_Interface_ListW(ref guid, null, buffer, len, 0) != 0) return Array.Empty<string>();
        return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    private static HIDP_CAPS? Caps(string path)
    {
        using var h = CreateFileW(path, 0, SHARE_RW, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (h.IsInvalid || !HidD_GetPreparsedData(h, out var data)) return null;
        try { return HidP_GetCaps(data, out var caps) == 0x00110000 ? caps : null; }
        finally { HidD_FreePreparsedData(data); }
    }
}
