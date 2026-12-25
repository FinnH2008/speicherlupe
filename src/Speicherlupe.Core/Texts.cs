using System.Globalization;

namespace Speicherlupe.Core;

public static class Texts
{
    public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Größe wie im Windows-Explorer, also mit 1024 gerechnet.</summary>
    public static string Size(long bytes)
    {
        string[] units = ["Byte", "KB", "MB", "GB", "TB"];
        var value = (double)Math.Max(0, bytes);
        var unit = 0;
        while (value >= 999.5 && unit < units.Length - 1) { value /= 1024; unit++; }
        var format = unit < 2 || value >= 99.95 ? "0" : unit == 2 && value >= 9.95 ? "0" : "0.0";
        return value.ToString(format, German) + " " + units[unit];
    }

    public static string Percent(double share) => share is > 0 and < 0.01
        ? "< 1 %"
        : share.ToString("P0", German).Replace('\u00a0', ' ');

    public static string Count(long count, string one, string many) =>
        count == 1 ? "1 " + one : count.ToString("N0", German) + " " + many;

    public static string Age(DateTime utc, DateTime now)
    {
        if (utc <= DateTime.UnixEpoch) return "unbekannt";
        var days = (now - utc).TotalDays;
        return days switch
        {
            < 1 => "heute",
            < 2 => "gestern",
            < 31 => $"vor {(int)days} Tagen",
            < 61 => "vor einem Monat",
            < 365 => $"vor {(int)(days / 30.4)} Monaten",
            < 730 => "vor einem Jahr",
            _ => $"vor {(int)(days / 365)} Jahren",
        };
    }
}
