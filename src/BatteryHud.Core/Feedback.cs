using System.Text;
using System.Text.RegularExpressions;

namespace BatteryHud.Core;

/// <summary>Відгуки й ідеї: готуємо заповнену форму на GitHub, нічого не відправляючи самі.</summary>
public static class Feedback
{
    public const string IssuesUrl = UpdateCheck.RepoUrl + "/issues";
    private const int MaxUrl = 7000;

    private static readonly Regex Mac = new(@"(?<![0-9A-Fa-f])(?:[0-9A-Fa-f]{2}[:\-]){5}[0-9A-Fa-f]{2}(?![0-9A-Fa-f])|(?<![0-9A-Fa-f])[0-9A-Fa-f]{12}(?![0-9A-Fa-f])", RegexOptions.Compiled);
    private static readonly Regex Serial = new(@"(?<=\\)[^\\\s|]*&[0-9A-Fa-f]{6,}[^\\\s|]*$", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex UserPath = new(@"(?i)[A-Z]:\\Users\\[^\\\s]+", RegexOptions.Compiled);

    /// <summary>Прибирає з тексту адреси Bluetooth, серійні номери й ім'я користувача Windows.</summary>
    public static string Redact(string text)
    {
        text = Mac.Replace(text, "XXXXXXXXXXXX");
        text = UserPath.Replace(text, @"C:\Users\…");
        return text;
    }

    /// <summary>Пристрій без імен і серійників: лише «шина\виробник-модель».</summary>
    public static string DeviceClass(string pnpId)
    {
        var parts = pnpId.Split('\\');
        return Redact(parts.Length >= 2 ? parts[0] + "\\" + parts[1] : parts[0]);
    }

    /// <summary>Посилання на нову тему GitHub із заповненими заголовком і текстом; довжину тримаємо в межах, які приймає браузер.</summary>
    public static string NewIssueUrl(string title, string intro, string details, string label)
    {
        string Build(string d) =>
            $"{UpdateCheck.RepoUrl}/issues/new?title={Uri.EscapeDataString(title)}&labels={Uri.EscapeDataString(label)}&body=" +
            Uri.EscapeDataString(d.Length == 0 ? intro : intro + "\n\n<details><summary>Технічні дані (створені програмою)</summary>\n\n```\n" + d + "\n```\n</details>");

        var cut = false;
        while (Build(details).Length > MaxUrl && details.Length > 0)
        {
            details = details[..(details.Length * 3 / 4)];
            cut = true;
        }
        if (cut) details = details.TrimEnd() + "\n… (скорочено; повний текст програма скопіювала в буфер обміну)";
        return Build(details);
    }

    public static string Intro(string kind, string version, string windows) => kind switch
    {
        "bug" => $"**Що сталося?**\n(опиши, що ти робив і що пішло не так)\n\n**Що мало бути?**\n\n---\nВерсія Voltglance: {version} · {windows}",
        "device" => $"**Який пристрій не видно?** (модель, як підключений: Bluetooth, USB-приймач, дріт)\n\n**Чи видно його заряд у Windows?** (Параметри → Bluetooth і пристрої)\n\n---\nВерсія Voltglance: {version} · {windows}",
        _ => $"**Яка ідея?**\n\n**Навіщо вона тобі?** (яку проблему вирішує)\n\n---\nВерсія Voltglance: {version} · {windows}",
    };
}
