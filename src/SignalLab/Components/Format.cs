using System.Globalization;

namespace SignalLab.Components;

public static class Format
{
    /// <summary>Simulated seconds as "09:42:00", with the day after the first.</summary>
    public static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Round(seconds));
        var hours = time.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        return time.Days > 0 ? $"d{time.Days + 1} {hours}" : hours;
    }

    public static string Number(double value, string format = "N1") => value.ToString(format, CultureInfo.InvariantCulture);

    public static string Percent(double value) => (value * 100).ToString("F1", CultureInfo.InvariantCulture) + "%";

    public static string Duration(double seconds) => seconds < 90 ? $"{seconds:F0} s" : seconds < 5400 ? $"{seconds / 60:F0} min"
        : (seconds / 3600).ToString("F1", CultureInfo.InvariantCulture) + " h";

    public static string Icon(string severity) => severity switch { "critical" => "\u2716", "serious" => "\u25B2", _ => "\u25CF" };
}
