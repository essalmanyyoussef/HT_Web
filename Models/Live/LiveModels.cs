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

// Quality: 30 second refresh, hour-bucketed so the page can slice any shift window.
public DateTime AggDay { get; set; }
public LiveDayAgg Today { get; set; } = new LiveDayAgg();
public LiveDayAgg Yesterday { get; set; } = new LiveDayAgg();

// Rework: BC appearances per day (oldest first), kept for 7 days.
public List<KeyValuePair<DateTime, Dictionary<string, int>>> BcDays { get; } =
new List<KeyValuePair<DateTime, Dictionary<string, int>>>();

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

public sealed class LiveBcRow
{
public long Id { get; set; }
public string? Bc { get; set; }
public DateTime DateEnd { get; set; }
}

