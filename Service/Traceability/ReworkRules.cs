using HT_Web.Models.Traceability;

namespace HT_Web.Services.Traceability;

/// <summary>
/// Derives the rework label of each process-history row. The insertion team does not set the
/// Rework column, so rework is detected from the data:
///  1. Same Travel Ticket + same Station + same Hostname repeated with a different TestDate:
///     the first pass is normal, the 2nd, 3rd... are "Rework #1", "Rework #2"...
///     (same station on a different hostname is normal flow, not rework).
///  2. An earlier NOK run in dbo.tests on the same hostname (the failed first attempt never
///     reaches correlations_trial): "After NOK test".
///  3. The DB Rework flag, when it is true.
/// </summary>
public static class ReworkRules
{
    public static bool IsFlagged(string? val)
    {
        var s = val?.Trim().ToUpperInvariant();
        return s == "Y" || s == "YES" || s == "TRUE" || s == "1" || s == "OUI";
    }

    private static string Norm(string? s) => (s ?? string.Empty).Trim().ToUpperInvariant();

    private static HashSet<string> Hosts(string? hostname) =>
        new HashSet<string>(
            (hostname ?? string.Empty)
                .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(h => h.ToUpperInvariant()),
            StringComparer.OrdinalIgnoreCase);

    public static void Apply(List<TraceabilityRecord> history, List<EtTestOverview>? tests)
    {
        if (history == null || history.Count == 0) return;
        foreach (var r in history) r.ReworkLabel = string.Empty;

        // Rule 1: repeat passes of the same ticket on the same station and hostname
        var repeatNo = new Dictionary<TraceabilityRecord, int>();
        var groupDates = new Dictionary<(string, string, string), List<DateTime>>();
        var groups = history
            .Where(r => !string.IsNullOrWhiteSpace(r.TravelTicketLabel) && !string.IsNullOrWhiteSpace(r.Station))
            .GroupBy(r => (Norm(r.TravelTicketLabel), Norm(r.Station), Norm(r.Hostname)));
        foreach (var g in groups)
        {
            var dates = g.Select(x => x.TestDate).Distinct().OrderBy(d => d).ToList();
            foreach (var r in g)
            {
                var idx = dates.IndexOf(r.TestDate);
                if (idx > 0) repeatNo[r] = idx;
            }
            groupDates[g.Key] = dates;
        }

        // Rule 2: an earlier NOK test run on the same hostname
        var nok = (tests ?? new List<EtTestOverview>())
            .Where(t => t.State != 0)
            .Select(t => (t.DateEnd, Hosts: Hosts(t.Hostname)))
            .ToList();

        foreach (var r in history)
        {
            repeatNo.TryGetValue(r, out var n);
            var rHosts = Hosts(r.Hostname);
            var afterNok = rHosts.Count > 0 &&
                nok.Any(t => t.DateEnd < r.TestDate && t.Hosts.Overlaps(rHosts));

            if (n > 0 && afterNok) r.ReworkLabel = $"Rework #{n} (after NOK test)";
            else if (n > 0) r.ReworkLabel = $"Rework #{n}";
            else if (afterNok) r.ReworkLabel = "After NOK test";
            else if (IsFlagged(r.Reworked)) r.ReworkLabel = "Rework (DB flag)";

            // attempts of this station: distinct passes + failed (NOK) runs before the last pass
            var key = (Norm(r.TravelTicketLabel), Norm(r.Station), Norm(r.Hostname));
            var passes = groupDates.TryGetValue(key, out var ds) ? ds.Count : 1;
            var last = ds != null && ds.Count > 0 ? ds[ds.Count - 1] : r.TestDate;
            var failed = rHosts.Count == 0 ? 0 : nok.Count(t => t.DateEnd < last && t.Hosts.Overlaps(rHosts));
            r.ReworkAttempts = passes + failed;
        }
    }

    /// <summary>"CLIPS (3 passes), Half Insertion (2 passes)" for stations that ran more than once (empty if none).</summary>
    public static string Summary(List<TraceabilityRecord>? history)
    {
        if (history == null) return string.Empty;
        var parts = history
            .Where(r => !string.IsNullOrWhiteSpace(r.Station) && r.ReworkAttempts > 1)
            .GroupBy(r => r.Station.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (Station: g.Key, Max: g.Max(x => x.ReworkAttempts), First: g.Min(x => x.TestDate)))
            .OrderBy(x => x.First)
            .Select(x => $"{x.Station} ({x.Max} passes)");
        return string.Join(", ", parts);
    }
}