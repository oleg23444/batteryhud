using System.Runtime.InteropServices;
using System.Text;
using BatteryHud.Core;

namespace BatteryHud.App;

/// <summary>
/// Читає заряд прямо з Windows (cfgmgr32), без PowerShell: займає мілісекунди замість секунд і не вантажить ноутбук.
/// </summary>
public static class Pnp
{
    private const uint PresentOnly = 0x100;
    private const uint TypeByte = 0x03, TypeBoolean = 0x11, TypeString = 0x12;

    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY
    {
        public Guid Format;
        public uint Id;
        public DEVPROPKEY(string guid, uint id) { Format = new Guid(guid); Id = id; }
    }

    private static DEVPROPKEY Battery = new("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
    private static DEVPROPKEY Connected = new("83DA6326-97A6-4088-9453-A1923F573B29", 15);
    private static DEVPROPKEY FriendlyName = new("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
    private static DEVPROPKEY Description = new("a45c254e-df1c-4efd-8020-67d146a850e0", 2);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_List_SizeW(out uint len, string? filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_ListW(string? filter, [Out] char[] buffer, uint len, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DEVPROPKEY key, out uint type, [Out] byte[] buffer, ref uint size, uint flags);

    private static readonly string[] Buses = { @"BTHENUM\", @"BTHLE\", @"BTHLEDEVICE\", @"BTH\", @"HID\", @"USB\" };

    public static List<PnpNode> Nodes()
    {
        var result = new List<PnpNode>();
        if (CM_Get_Device_ID_List_SizeW(out var len, null, PresentOnly) != 0 || len < 2)
            throw new InvalidOperationException("Windows не віддала список пристроїв");
        var buffer = new char[len];
        if (CM_Get_Device_ID_ListW(null, buffer, len, PresentOnly) != 0)
            throw new InvalidOperationException("Windows не віддала список пристроїв");

        var value = new byte[512];
        foreach (var id in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Buses.Any(b => id.StartsWith(b, StringComparison.OrdinalIgnoreCase))) continue;
            if (CM_Locate_DevNodeW(out var node, id, 0) != 0) continue;

            int? battery = Read(node, ref Battery, value, out var type) > 0 && type == TypeByte ? value[0] : null;
            bool? connected = Read(node, ref Connected, value, out type) > 0 && type == TypeBoolean ? value[0] != 0 : null;
            var name = Text(node, ref FriendlyName, value) ?? Text(node, ref Description, value) ?? "";
            result.Add(new PnpNode(id, name, battery, connected));
        }
        return result;
    }

    private static int Read(uint node, ref DEVPROPKEY key, byte[] buffer, out uint type)
    {
        var size = (uint)buffer.Length;
        return CM_Get_DevNode_PropertyW(node, ref key, out type, buffer, ref size, 0) == 0 ? (int)size : 0;
    }

    private static string? Text(uint node, ref DEVPROPKEY key, byte[] buffer)
    {
        var size = Read(node, ref key, buffer, out var type);
        return size > 2 && type == TypeString ? Encoding.Unicode.GetString(buffer, 0, size).TrimEnd('\0') : null;
    }
}

public sealed class Scanner
{
    public string LastError { get; private set; } = "";
    public string MouseLog { get; private set; } = "";
    public string AirPodsLog { get; private set; } = "";
    public string GattLog { get; private set; } = "";
    public string GamepadLog { get; private set; } = "";
    public List<PnpNode> LastNodes { get; private set; } = new();

    public async Task<List<DeviceReading>> ScanAsync(bool airPods)
    {
        var list = new List<DeviceReading>();
        var mouse = Task.Run(MouseReader.ReadAsync);
        try
        {
            LastNodes = await Task.Run(Pnp.Nodes).ConfigureAwait(false);
            list.AddRange(PnpMerger.Merge(LastNodes));
            LastError = "";
        }
        catch (Exception ex) { LastError = ex.Message; }

        if (airPods)
        {
            try
            {
                var (readings, log) = await AirPodsReader.ReadAsync(LastNodes).ConfigureAwait(false);
                AirPodsLog = log;
                // Якщо раптом Windows сама віддала заряд — не дублюємо.
                list.AddRange(readings.Where(r => !list.Any(x => x.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase))));
            }
            catch (Exception ex) { AirPodsLog = "Помилка: " + ex.Message; }
        }

        try
        {
            var (reading, log) = await mouse.ConfigureAwait(false);
            MouseLog = log;
            if (reading is not null) list.Add(reading);
        }
        catch (Exception ex) { MouseLog = "Помилка: " + ex.Message; }

        try
        {
            var (pads, log) = GamepadReader.Read();
            GamepadLog = log;
            list.AddRange(pads.Where(r => !list.Any(x => x.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase))));
        }
        catch (Exception ex) { GamepadLog = "Помилка: " + ex.Message; }

        try
        {
            var (le, log) = await GattBattery.ReadAsync(list).ConfigureAwait(false);
            GattLog = log;
            list.AddRange(le);
        }
        catch (Exception ex) { GattLog = "Помилка: " + ex.Message; }

        if (Laptop() is { } laptop) list.Add(laptop);
        return list;
    }

    private static DeviceReading? Laptop()
    {
        var ps = System.Windows.Forms.SystemInformation.PowerStatus;
        if (ps.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)
            || ps.BatteryLifePercent is not (>= 0f and <= 1f)) return null;
        var charging = ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
        return new DeviceReading("laptop", "Ноутбук", (int)Math.Round(ps.BatteryLifePercent * 100), true, charging);
    }
}
