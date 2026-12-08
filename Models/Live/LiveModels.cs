namespace HT_Web.Models.Live;

// One open live screen. The collector only queries a plant while at least one watch is alive.
public sealed class LiveWatch
{
public required string Site { get; init; }
public required string Level { get; init; }
public required string Value { get; init; }
public DateTime LastHeartbeatUtc { get; set; } = DateTime.UtcNow;
public string Key => Site + "|" + Level + "|" + Value;
}

// Everything one plant screen needs, fed by LiveCollector. Read under Sync.
public sealed class LiveSnapshot
{
public object Sync { get; } = new object();
public string Site { get; set; } = "";
public bool HasData { get; set; }
public DateTime? UpdatedAtLocal { get; set; }
public string? Error { get; set; }

// Production: hourly refresh from the aggregated table. Rows cover today and yesterday.
public DateTime? ProductionRefreshedAtLocal { get; set; }
public List<LiveProductionRow> ProductionRows { get; } = new List<LiveProductionRow>();
 // Every ET bank seen in the last 7 days (feeds the Customer / Project / Family choices).
 public List<string> KnownBanks { get; } = new List<string>();
 // Hourly production per bank for the 4 weeks before yesterday (feeds the last 3 days comparison).
 public List<LiveProductionRow> HistoryRows { get; } = new List<LiveProductionRow>();

// Quality: 30 second refresh, hour-bucketed so the page can slice any shift window.
public DateTime AggDay { get; set; }
public LiveDayAgg Today { get; set; } = new LiveDayAgg();
public LiveDayAgg Yesterday { get; set; } = new LiveDayAgg();

// Rework: BC appearances per day (oldest first), kept for 7 days.
public List<KeyValuePair<DateTime, Dictionary<string, int>>> BcDays { get; } =
 new List<KeyValuePair<DateTime, Dictionary<string, int>>>();

 // Rework of today per machine: BC to (machine to count), so the rework card can follow the filter. lv-fresh49
 public Dictionary<string, Dictionary<string, int>> BcHostToday { get; } =
 new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);

public List<LiveClearedItem> LatestCleared { get; } = new List<LiveClearedItem>();
}

public sealed class LiveProductionRow
{
public DateTime Date { get; set; }
public int Hour { get; set; }
public string Hostname { get; set; } = "";
public string Bank { get; set; } = "";
public string Ref { get; set; } = "";
public int TotalQty { get; set; }
}

public sealed class LiveDayAgg
{
public Dictionary<string, int[]> OkTestsByBankHour { get; } = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
public Dictionary<string, int[]> NokTestsByBankHour { get; } = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
public Dictionary<string, int[]> OkTestsByHostHour { get; } = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
public Dictionary<string, int[]> NokTestsByHostHour { get; } = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
public Dictionary<string, Dictionary<int, int[]>> DefectsByBankTypeHour { get; } = new Dictionary<string, Dictionary<int, int[]>>(StringComparer.OrdinalIgnoreCase);
public Dictionary<string, Dictionary<int, int[]>> DefectsByHostTypeHour { get; } = new Dictionary<string, Dictionary<int, int[]>>(StringComparer.OrdinalIgnoreCase);
public Dictionary<string, long[]> ClearTimeSumByBankHour { get; } = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
public Dictionary<string, long[]> ClearTimeSumByHostHour { get; } = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
public Dictionary<string, LiveLastTest> LastTestByHost { get; } = new Dictionary<string, LiveLastTest>(StringComparer.OrdinalIgnoreCase);
 // Repeating issues: counts per pair and hour (capped, see LiveRepeats).
 public Dictionary<string, LiveRepeatBucket> RepeatBuckets { get; } = new Dictionary<string, LiveRepeatBucket>(StringComparer.Ordinal);
 public int RepeatKeysDropped { get; set; }
}

public sealed class LiveLastTest
{
public DateTime DateEnd { get; set; }
public int State { get; set; }
public int? Type { get; set; }
public string? Counterpart1 { get; set; }
public string? Object { get; set; }
public string? Ref { get; set; }
public string? Bank { get; set; }
}

public sealed class LiveClearedItem
{
public DateTime ClearedAt { get; set; }
public string Hostname { get; set; } = "";
public string? Bank { get; set; }
public int Type { get; set; }
public string? Counterpart1 { get; set; }
public string? Object { get; set; }
public int TimeUSeconds { get; set; }
}

public sealed class LiveRepeatBucket
{
 public int Type { get; set; }
 public string Bank { get; set; } = "";
 public string Pair { get; set; } = "";
 public string C1 { get; set; } = "";
 public string C2 { get; set; } = "";
 public string Object { get; set; } = "";
 public string Cpv1 { get; set; } = "";
 public string Cpv2 { get; set; } = "";
 public int[] Hours { get; } = new int[24];
}

// Which tests and production rows the live dashboard counts. One default for every plant; a plant with its own
// naming can get its own entry in PerPlant (key = the plant name used by the app). lv-rules51
public sealed class LiveTestRule
{
 // The test label (Test column of the production table) is electrical if it contains one of these words anywhere (for example ELEC in Electric, ELECTRIC).
 public string[] ElecContains { get; init; } = new[] { "ELEC" };
 // ...or if it contains one of these as a separate word. Separators are a space, underscore or hyphen,
 // so SOMETHING-ET, SOMETHING_ET and ET FINAL count, while SET, RESET, NETWORK and TEST do not. Digits are not separators (ET2 does not count).
 public string[] EtWords { get; init; } = new[] { "ET" };
 // Tests with one of these in their Ref are tester checks (Antimaster, vacuum, bad sample) and are not counted.
 public string[] IgnoreRefs { get; init; } = new[] { "ANTIMASTER", "VACUUM", "VACCUM", "BAD SAMPLE" };
}

public static class LiveTestRules
{
 public static readonly LiveTestRule Default = new LiveTestRule();

 // Example: ["Plant name"] = new LiveTestRule { ElecContains = new[] { "ELEC", "EOL" }, EtWords = new[] { "ET" }, IgnoreRefs = new[] { "ANTIMASTER", "MASTER" } },
 public static readonly Dictionary<string, LiveTestRule> PerPlant =
 new Dictionary<string, LiveTestRule>(StringComparer.OrdinalIgnoreCase);

 public static LiveTestRule For(string? site) =>
 !string.IsNullOrWhiteSpace(site) && PerPlant.TryGetValue(site.Trim(), out var r) ? r : Default;

 // Only letters, digits and single spaces survive: the words end up inside SQL text, so nothing else is allowed through.
 private static IEnumerable<string> Clean(IEnumerable<string>? words) =>
 (words ?? Array.Empty<string>())
 .Select(w => string.Join(" ", new string((w ?? "").ToUpperInvariant().Where(c => char.IsLetterOrDigit(c) || c == ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries)))
 .Where(w => w.Length > 0)
 .Distinct();

 private static string Norm(string? s) => (s ?? "").ToUpperInvariant().Replace('_', ' ').Replace('-', ' ');

 public static bool IsElectrical(LiveTestRule rule, string? label)
 {
 if (string.IsNullOrWhiteSpace(label)) return false;
 var up = label.ToUpperInvariant();
 if (Clean(rule.ElecContains).Any(w => up.Contains(w, StringComparison.Ordinal))) return true;
 var padded = " " + Norm(label) + " ";
 return Clean(rule.EtWords).Any(w => padded.Contains(" " + w + " ", StringComparison.Ordinal));
 }

 public static bool IsCheckRef(LiveTestRule rule, string? testRef)
 {
 var up = (testRef ?? "").ToUpperInvariant();
 return Clean(rule.IgnoreRefs).Any(w => up.Contains(w, StringComparison.Ordinal));
 }

 // SQL twin of IsElectrical, for a column name. UPPER keeps it case-insensitive on any collation.
 public static string ElectricalSql(LiveTestRule rule, string column)
 {
 var parts = new List<string>();
 foreach (var w in Clean(rule.ElecContains)) parts.Add($"UPPER({column}) LIKE '%{w}%'");
 foreach (var w in Clean(rule.EtWords)) parts.Add($"(' ' + REPLACE(REPLACE(UPPER({column}), '_', ' '), '-', ' ') + ' ') LIKE '% {w} %'");
 return parts.Count == 0 ? "1 = 0" : "(" + string.Join(" OR ", parts) + ")";
 }

 // SQL twin of "not IsCheckRef".
 public static string NotCheckRefSql(LiveTestRule rule, string column)
 {
 var parts = Clean(rule.IgnoreRefs).Select(w => $"UPPER(COALESCE({column}, '')) NOT LIKE '%{w}%'").ToList();
 return parts.Count == 0 ? "1 = 1" : "(" + string.Join(" AND ", parts) + ")";
 }
}

// Raw rows, used only between LiveRepository and LiveCollector.
public sealed class LiveDefectRow
{
public long Id { get; set; }
public string Hostname { get; set; } = "";
public string? Bank { get; set; }
public int Type { get; set; }
public string? Counterpart1 { get; set; }
public string? Counterpart2 { get; set; }
public string? Object { get; set; }
 public string? Cpv1 { get; set; }
 public string? Cpv2 { get; set; }
 public DateTime? DateBegin { get; set; }
public DateTime DateEnd { get; set; }
public int TimeU { get; set; }
}

public sealed class LiveTestRow
{
public long Id { get; set; }
public string Hostname { get; set; } = "";
public string? Bank { get; set; }
public string? Ref { get; set; }
public int? State { get; set; }
public int? Type { get; set; }
public string? Counterpart1 { get; set; }
public string? Object { get; set; }
public DateTime DateEnd { get; set; }
}

// Output rows counted live from the electrical correlations (current and previous hour only).
public sealed class LiveOutputRow
{
 public DateTime Date { get; set; }
 public int Hour { get; set; }
 public string? Hostname { get; set; }
 public string? Ref { get; set; }
 public int Qty { get; set; }
}

public sealed class LiveBcRow
{
public long Id { get; set; }
public string? Bc { get; set; }
 public string? Hostname { get; set; }
public DateTime DateEnd { get; set; }
}

