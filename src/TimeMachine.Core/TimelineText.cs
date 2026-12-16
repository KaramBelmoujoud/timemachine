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

    /// <summary>For a sentence: "today at 09:30", "yesterday at 18:00", "on Monday 7 December at 08:00", "on 8 December 2025 at 08:00".</summary>
    public static string When(DateTime local, DateTime nowLocal)
    {
        var time = local.ToString("HH:mm", Inv);
        if (local.Date == nowLocal.Date) return "today at " + time;
        if (local.Date == nowLocal.Date.AddDays(-1)) return "yesterday at " + time;
        if (local.Year == nowLocal.Year) return "on " + local.ToString("dddd d MMMM", Inv) + " at " + time;
        return "on " + local.ToString("d MMMM yyyy", Inv) + " at " + time;
    }

    /// <summary>Heading for a day in the history list: "Today", "Yesterday", "Monday 7 December", "8 December 2025".</summary>
    public static string Day(DateTime local, DateTime nowLocal)
    {
        if (local.Date == nowLocal.Date) return "Today";
        if (local.Date == nowLocal.Date.AddDays(-1)) return "Yesterday";
        return local.Year == nowLocal.Year ? local.ToString("dddd d MMMM", Inv) : local.ToString("d MMMM yyyy", Inv);
    }

    /// <summary>"3 items deleted and 1 changed since then." or "Nothing has been deleted or changed here since then."</summary>
    public static string Summary(int deleted, int changed, int added)
    {
        if (deleted == 0 && changed == 0)
            return added == 0 ? "Nothing has changed here since then." : $"Nothing has been deleted or changed here since then ({Count(added, "new item")} added).";
        var parts = new List<string>(2);
        if (deleted > 0) parts.Add($"{Count(deleted, "item")} deleted");
        if (changed > 0) parts.Add(deleted > 0 ? $"{changed} changed" : $"{Count(changed, "item")} changed");
        return string.Join(" and ", parts) + " since then.";
    }

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    /// <summary>"1.2 MB" style sizes.</summary>
    public static string Size(long bytes)
    {
        string[] units = ["bytes", "KB", "MB", "GB", "TB"];
        double v = bytes; var u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes} bytes" : v.ToString(v < 10 ? "0.0" : "0", Inv) + " " + units[u];
    }
}
