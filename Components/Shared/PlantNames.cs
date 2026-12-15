using System.Text.RegularExpressions;

namespace HT_Web.Components.Shared;

// Display names for the plants. Only what is shown on screen changes:
// the raw plant value is still what is sent to the web service and used in queries.
public static class PlantNames
{
    private static readonly Dictionary<string, (string Name, string Country)> Map =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["K1"] = ("KENITRA 1", "MOROCCO"),
            ["K2"] = ("KENITRA 2", "MOROCCO"),
            ["MFZ"] = ("KENITRA MFZ", "MOROCCO"),
            ["AA"] = ("AIN AOUDA", "MOROCCO"),
            ["Skirat"] = ("SKHIRAT", "MOROCCO"),
            ["Monastir"] = ("MONASTIR", "TUNISIA"),
            ["PortSaid"] = ("PORT SAID", "EGYPT"),
            ["SixthOctober"] = ("6TH OCTOBER", "EGYPT"),
            ["TenthRamadan"] = ("10TH RAMADAN", "EGYPT"),
            ["Deva"] = ("DEVA", "ROMANIA"),
            ["Alba"] = ("ALBA", "ROMANIA"),
        };

    private static readonly string[] CountryOrder = { "MOROCCO", "TUNISIA", "EGYPT", "ROMANIA" };

    // Plain text (CSV, PDF, file names, tooltips, chart labels). Unknown names stay as they are.
    public static string Display(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw ?? string.Empty;
        return Map.TryGetValue(raw.Trim(), out var v) ? v.Name : raw;
    }

    // Same as Display, but keeps the "ALL" scope value as it is.
    public static string DisplayOrAll(string? raw) => raw == "ALL" ? "ALL" : Display(raw);

    public static string Country(string? raw) =>
        !string.IsNullOrWhiteSpace(raw) && Map.TryGetValue(raw.Trim(), out var v) ? v.Country : string.Empty;

    // Safe for a file name: "6TH_OCTOBER".
    public static string FileName(string? raw) =>
        Regex.Replace(Display(raw).Trim(), @"[^A-Za-z0-9]+", "_").Trim('_');

    // Plants grouped by country, in a fixed order. Plants without a known country go last, without a label.
    public static List<(string Country, List<string> Plants)> GroupByCountry(IEnumerable<string> raws)
    {
        var list = raws.ToList();
        var res = new List<(string, List<string>)>();
        foreach (var c in CountryOrder)
        {
            var g = list.Where(r => Country(r) == c).ToList();
            if (g.Count > 0) res.Add((c, g));
        }
        var rest = list.Where(r => Country(r).Length == 0).ToList();
        if (rest.Count > 0) res.Add((string.Empty, rest));
        return res;
    }
}

