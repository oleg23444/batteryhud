namespace BatteryHud.Core;

/// <summary>Звіт діагностики пишеться файлом, щоб не копіювати текст вручну.</summary>
public static class ReportFile
{
    public const string Name = "Діагностика.txt";

    /// <summary>Пише в першу папку, куди вдається. Повертає шлях або null.</summary>
    public static string? Save(string text, params string[] folders)
    {
        foreach (var dir in folders)
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            try
            {
                var path = Path.Combine(dir, Name);
                File.WriteAllText(path, text);
                return path;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }
}
