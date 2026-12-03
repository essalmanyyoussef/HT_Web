namespace HT_Web.Components.Shared;

public static class DisplayFormat
{
    // Seconds to a short human-readable duration: 45 -> "45s", 3757 -> "1h 2m 37s".
    public static string Duration(double seconds)
    {
        var ts = TimeSpan.FromSeconds(seconds);
        var parts = new List<string>();
        if (ts.Days > 0) parts.Add($"{ts.Days}d");
        if (ts.Hours > 0) parts.Add($"{ts.Hours}h");
        if (ts.Minutes > 0) parts.Add($"{ts.Minutes}m");
        if (ts.Seconds > 0 || parts.Count == 0) parts.Add($"{ts.Seconds}s");
        return string.Join(" ", parts);
    }
}