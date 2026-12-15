using System.Globalization;

namespace TimeMachine.Core;

/// <summary>Human labels for points on the timeline.</summary>
public static class TimelineText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>"Today, 14:00", "Yesterday, 09:30", "Mon 8 Dec, 18:00", or "8 Dec 2025" for another year.</summary>
    public static string Label(DateTime local, DateTime nowLocal)
    {
        var day = local.Date;
        if (day == nowLocal.Date) return "Today, " + local.ToString("HH:mm", Inv);
        if (day == nowLocal.Date.AddDays(-1)) return "Yesterday, " + local.ToString("HH:mm", Inv);
        if (local.Year == nowLocal.Year) return local.ToString("ddd d MMM, HH:mm", Inv);
        return local.ToString("d MMM yyyy", Inv);
    }

    /// <summary>"3 deleted, 5 changed since then" or "No changes since then".</summary>
    public static string Summary(int deleted, int changed, int added)
    {
        var parts = new List<string>(3);
        if (deleted > 0) parts.Add($"{deleted} deleted");
        if (changed > 0) parts.Add($"{changed} changed");
        if (added > 0) parts.Add($"{added} new");
        return parts.Count == 0 ? "No changes since then" : string.Join(", ", parts) + " since then";
    }

    /// <summary>"1.2 MB" style sizes.</summary>
    public static string Size(long bytes)
    {
        string[] units = ["bytes", "KB", "MB", "GB", "TB"];
        double v = bytes; var u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes} bytes" : v.ToString(v < 10 ? "0.0" : "0", Inv) + " " + units[u];
    }
}
