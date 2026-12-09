using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using BatteryHud.Core;

namespace BatteryHud.App;

/// <summary>Перевірка й встановлення оновлень із GitHub Releases.</summary>
public static class UpdateService
{
    private static readonly HttpClient Http = Create();

    private static HttpClient Create()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Voltglance-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    /// <summary>Остання версія з GitHub; null, якщо немає мережі чи релізів.</summary>
    public static async Task<ReleaseInfo?> LatestAsync()
    {
        try { return UpdateCheck.ParseRelease(await Http.GetStringAsync(UpdateCheck.LatestApi)); }
        catch { return null; }
    }

    /// <summary>Завантажує установник, звіряє контрольну суму й запускає його тихо. Повертає текст помилки або null.</summary>
    public static async Task<string?> InstallAsync(ReleaseInfo release)
    {
        if (release.AssetUrl is null) return "У цьому релізі немає установника.";
        try
        {
            var path = Path.Combine(Path.GetTempPath(), $"Voltglance-Setup-{release.Version}.exe");
            using (var response = await Http.GetAsync(release.AssetUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                await using var file = File.Create(path);
                await response.Content.CopyToAsync(file);
            }
            if (release.Sha256 is not null)
            {
                await using var f = File.OpenRead(path);
                var hash = Convert.ToHexString(await SHA256.HashDataAsync(f)).ToLowerInvariant();
                if (hash != release.Sha256) { File.Delete(path); return "Контрольна сума не збіглась — файл пошкоджено, оновлення скасовано."; }
            }
            // /S: без вікон. Установник сам закриє цю програму, замінить файли й запустить нову версію.
            Process.Start(new ProcessStartInfo(path, "/S") { UseShellExecute = true });
            return null;
        }
        catch (Exception e) { return "Не вдалося оновити: " + e.Message; }
    }

    public static void OpenGitHub(string? url = null)
    {
        try { Process.Start(new ProcessStartInfo(url ?? UpdateCheck.RepoUrl) { UseShellExecute = true }); } catch { }
    }
}
