using System.Collections.Concurrent;
using HT_Web.Models.Configuration;
using HT_Web.Models.Live;
using HT_Web.Repositories;

namespace HT_Web.Services.Live;

// One background loop feeds every live screen from memory.
// A plant is only queried while at least one screen on it sends heartbeats;
// 15 minutes after the last screen closes, that plant costs the database nothing.
public sealed class LiveCollector : BackgroundService
{
private static readonly TimeSpan Cycle = TimeSpan.FromSeconds(30);
private static readonly TimeSpan WatchTtl = TimeSpan.FromMinutes(15);
private static readonly TimeSpan ProductionRefresh = TimeSpan.FromMinutes(60);
 private static readonly TimeSpan HistoryRefresh = TimeSpan.FromHours(3);
private static readonly TimeSpan RowOverlap = TimeSpan.FromMinutes(2);
private const long DefectOverlapIds = 2000;
private const int MaxParallelPlants = 3;

private readonly IServiceScopeFactory _scopeFactory;
private readonly ILogger<LiveCollector> _logger;
private readonly ConcurrentDictionary<string, LiveWatch> _watches = new(StringComparer.OrdinalIgnoreCase);
private readonly ConcurrentDictionary<string, PlantState> _plants = new(StringComparer.OrdinalIgnoreCase);
private readonly SemaphoreSlim _plantSlots = new(MaxParallelPlants, MaxParallelPlants);

public LiveCollector(IServiceScopeFactory scopeFactory, ILogger<LiveCollector> logger)
{
_scopeFactory = scopeFactory;
_logger = logger;
}

public bool RegisterWatch(string site, string level, string value)
{
if (!SiteConfigurations.Sites.Any(x => string.Equals(x.Site, site, StringComparison.OrdinalIgnoreCase)))
return false;
var watch = new LiveWatch { Site = site, Level = level, Value = value };
_watches.AddOrUpdate(watch.Key, watch, (_, old) => { old.LastHeartbeatUtc = DateTime.UtcNow; return old; });
return true;
}

public void Heartbeat(string key)
{
if (_watches.TryGetValue(key, out var watch))
watch.LastHeartbeatUtc = DateTime.UtcNow;
}

public LiveSnapshot? GetSnapshot(string site)
=> _plants.TryGetValue(site, out var state) ? state.Snapshot : null;

protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
while (!stoppingToken.IsCancellationRequested)
{
try
{
await RunCycleAsync(stoppingToken);
}
catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
{
break;
}
catch (Exception ex)
{
_logger.LogError(ex, "Live collector cycle failed");
}

try
{
await Task.Delay(Cycle, stoppingToken);
}
catch (OperationCanceledException)
{
break;
}
}
}

private async Task RunCycleAsync(CancellationToken ct)
{
var now = DateTime.UtcNow;
foreach (var kv in _watches)
{
if (now - kv.Value.LastHeartbeatUtc > WatchTtl)
_watches.TryRemove(kv.Key, out _);
}

var sites = _watches.Values
.Select(w => w.Site)
.Distinct(StringComparer.OrdinalIgnoreCase)
.ToList();

var tasks = new List<Task>();
foreach (var site in sites)
{
if (!await _plantSlots.WaitAsync(0, ct))
break;
tasks.Add(Task.Run(async () =>
{
try
{
await RunPlantAsync(site, ct);
}
finally
{
_plantSlots.Release();
}
}, ct));
}
await Task.WhenAll(tasks);
}

private async Task RunPlantAsync(string site, CancellationToken ct)
{
var state = _plants.GetOrAdd(site, s => new PlantState { Snapshot = new LiveSnapshot { Site = s } });
if (!await state.Gate.WaitAsync(0, ct))
return; // previous cycle for this plant is still running
try
{
if (state.SkipCycles > 0)
{
state.SkipCycles--;
return;
}
using var scope = _scopeFactory.CreateScope();
var repo = scope.ServiceProvider.GetRequiredService<LiveRepository>();
await RefreshPlantAsync(site, state, repo, ct);
state.Failures = 0;
}
catch (Exception ex)
{
state.Failures++;
state.SkipCycles = Math.Min(state.Failures * 2, 10); // circuit breaker: back off, never hot-retry
lock (state.Snapshot.Sync)
{
state.Snapshot.Error = ex.Message;
}
_logger.LogWarning(ex, "Live collector: plant {Site} cycle failed (strike {Failures})", site, state.Failures);
}
finally
{
state.Gate.Release();
}
}

private async Task RefreshPlantAsync(string site, PlantState state, LiveRepository repo, CancellationToken ct)
{
var snap = state.Snapshot;
var serverNow = await repo.GetServerNowAsync(site, ct);
var day = serverNow.Date;

// Hourly: production rows (also the source of the plant's station list).
bool needProduction;
lock (snap.Sync)
{
needProduction = state.LastProductionRefreshLocal == null
|| serverNow - state.LastProductionRefreshLocal.Value > ProductionRefresh
|| snap.ProductionRows.Count == 0;
}
if (needProduction)
{
var rows = await repo.GetProductionAsync(site, day.AddDays(-1), day, ct);
 var banks = await repo.GetBanksAsync(site, day.AddDays(-7), day, ct);
state.LastProductionRefreshLocal = serverNow;
lock (snap.Sync)
{
snap.ProductionRows.Clear();
snap.ProductionRows.AddRange(rows);
 state.AggRows = rows;
 snap.KnownBanks.Clear();
 snap.KnownBanks.AddRange(banks);
snap.ProductionRefreshedAtLocal = serverNow;
}
}

// Every 3 hours (and once per new day): hourly output of the 4 weeks before yesterday, for the last 3 days comparison.
 bool needHistory;
 lock (snap.Sync)
 {
 needHistory = state.LastHistoryRefreshLocal == null
 || state.LastHistoryDay != day
 || serverNow - state.LastHistoryRefreshLocal.Value > HistoryRefresh;
 }
 if (needHistory)
 {
 state.LastHistoryRefreshLocal = serverNow;
 state.LastHistoryDay = day;
 try
 {
 var hist = await repo.GetProductionHistoryAsync(site, day.AddDays(-30), day.AddDays(-2), ct);
 lock (snap.Sync)
 {
 snap.HistoryRows.Clear();
 snap.HistoryRows.AddRange(hist);
 }
 }
 catch (OperationCanceledException) { throw; }
 catch { }
 }

 List<LiveProductionRow> prodRows;
lock (snap.Sync)
{
prodRows = snap.ProductionRows.ToList();
}
foreach (var h in prodRows.Select(r => r.Hostname))
{
if (!string.IsNullOrWhiteSpace(h))
state.KnownHosts.Add(h);
}
var hosts = state.KnownHosts.ToList();

 // Output of the current and previous hour from the live correlations (the hourly aggregation lags up to an hour).
 if (hosts.Count > 0)
 {
 try
 {
 var liveOut = await repo.GetLiveOutputSinceAsync(site, hosts, serverNow.Date.AddHours(serverNow.Hour - 1), ct);
 lock (snap.Sync)
 {
 MergeLiveOutput(snap, state, liveOut);
 }
 }
 catch (OperationCanceledException) { throw; }
 catch { }
 }

// New plant-local day: rotate the aggregates and re-anchor the defect watermark.
if (snap.AggDay != day)
{
lock (snap.Sync)
{
snap.Yesterday = snap.Today;
snap.Today = new LiveDayAgg();
snap.AggDay = day;
 snap.BcHostToday.Clear();
}
state.LastDefectId = 0;
state.LastTestEnd = DateTime.MinValue;
state.LastTestEndIds.Clear();
PruneBcDays(snap, day);
}

// Defects: anchor once per day by binary search on the clustered ID, then pure ID ranges.
if (state.LastDefectId == 0)
{
var maxId = await repo.GetMaxSolvedErrorIdAsync(site, ct);
state.LastDefectId = await FindDayAnchorAsync(repo, site, maxId, day, ct);
}
var defects = await repo.GetSolvedErrorsSinceIdAsync(
site, Math.Max(0, state.LastDefectId - DefectOverlapIds), day, ct);
lock (snap.Sync)
{
foreach (var d in defects.Where(d => d.Id > state.LastDefectId).OrderBy(d => d.Id))
{
AggregateDefect(snap, d);
}
if (defects.Count > 0)
state.LastDefectId = defects.Max(d => d.Id);
}

if (hosts.Count > 0)
{
// Tests: incremental by (Hostname, DateEnd) index seeks.
var testSince = state.LastTestEnd == DateTime.MinValue ? day : state.LastTestEnd - RowOverlap;
var tests = await repo.GetTestsSinceAsync(site, hosts, testSince, ct);
lock (snap.Sync)
{
foreach (var t in tests.OrderBy(t => t.DateEnd).ThenBy(t => t.Id))
{
if (t.DateEnd < state.LastTestEnd
|| (t.DateEnd == state.LastTestEnd && state.LastTestEndIds.Contains(t.Id)))
continue;
AggregateTest(snap.Today, t);
if (t.DateEnd > state.LastTestEnd)
{
state.LastTestEnd = t.DateEnd;
state.LastTestEndIds.Clear();
}
state.LastTestEndIds.Add(t.Id);
}
}

// Rework: BC appearances. Cold start backfills 7 days once (one indexed read),
// then incremental. Rows are written once and never change, so accumulation is exact.
var corrSince = !state.BcBackfilled
? day.AddDays(-7)
: (state.LastCorrEnd == DateTime.MinValue ? day : state.LastCorrEnd - RowOverlap);
var cors = await repo.GetCorrelationsSinceAsync(site, hosts, corrSince, ct);
lock (snap.Sync)
{
foreach (var c in cors.OrderBy(c => c.DateEnd).ThenBy(c => c.Id))
{
if (string.IsNullOrWhiteSpace(c.Bc))
continue;
if (state.BcBackfilled
&& (c.DateEnd < state.LastCorrEnd
|| (c.DateEnd == state.LastCorrEnd && state.LastCorrEndIds.Contains(c.Id))))
continue;
var bcDay = c.DateEnd.Date;
var entry = snap.BcDays.FirstOrDefault(kv => kv.Key == bcDay);
Dictionary<string, int> map;
if (entry.Value == null)
{
map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
snap.BcDays.Add(new KeyValuePair<DateTime, Dictionary<string, int>>(bcDay, map));
snap.BcDays.Sort((a, b) => a.Key.CompareTo(b.Key));
}
else
{
map = entry.Value;
}
map[c.Bc] = map.TryGetValue(c.Bc, out var n) ? n + 1 : 1;
 if (c.DateEnd.Date == day && !string.IsNullOrWhiteSpace(c.Hostname))
 {
 if (!snap.BcHostToday.TryGetValue(c.Bc, out var hostMap))
 {
 hostMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
 snap.BcHostToday[c.Bc] = hostMap;
 }
 hostMap[c.Hostname] = hostMap.TryGetValue(c.Hostname, out var hostN) ? hostN + 1 : 1;
 }
if (c.DateEnd > state.LastCorrEnd)
{
state.LastCorrEnd = c.DateEnd;
state.LastCorrEndIds.Clear();
}
state.LastCorrEndIds.Add(c.Id);
}
state.BcBackfilled = true;
PruneBcDays(snap, day);
}
}

lock (snap.Sync)
{
snap.UpdatedAtLocal = serverNow;
snap.HasData = true;
snap.Error = null;
}
}

// Highest ID whose DateEnd is before the day: reads after it stay inside today.
// About 28 single-row clustered seeks, a few dozen reads in total.
private static async Task<long> FindDayAnchorAsync(
LiveRepository repo, string site, long maxId, DateTime day, CancellationToken ct)
{
long lo = 0, hi = maxId;
while (lo < hi)
{
var mid = (lo + hi + 1) / 2;
var dateEnd = await repo.GetSolvedErrorDateEndAtIdAsync(site, mid, ct);
if (dateEnd == null || dateEnd.Value < day)
lo = mid;
else
hi = mid - 1;
}
return lo;
}

private static void AggregateDefect(LiveSnapshot snap, LiveDefectRow d)
{
var agg = snap.Today;
var h = d.DateEnd.Hour;
var bank = d.Bank ?? "";
var host = d.Hostname;
TypeHourBucket(agg.DefectsByBankTypeHour, bank, d.Type)[h]++;
TypeHourBucket(agg.DefectsByHostTypeHour, host, d.Type)[h]++;
 LiveRepeats.Add(agg, bank, h, d.Type, d.Counterpart1, d.Counterpart2, d.Object, d.Cpv1, d.Cpv2); // lv-rep47
LongHourBucket(agg.ClearTimeSumByBankHour, bank)[h] += d.TimeU;
LongHourBucket(agg.ClearTimeSumByHostHour, host)[h] += d.TimeU;
snap.LatestCleared.Insert(0, new LiveClearedItem
{
ClearedAt = d.DateEnd,
Hostname = host,
Bank = d.Bank,
Type = d.Type,
Counterpart1 = d.Counterpart1,
Object = d.Object,
TimeUSeconds = d.TimeU
});
if (snap.LatestCleared.Count > 50)
snap.LatestCleared.RemoveRange(50, snap.LatestCleared.Count - 50);
}

private static void AggregateTest(LiveDayAgg agg, LiveTestRow t)
{
var h = t.DateEnd.Hour;
var bank = t.Bank ?? "";
var host = t.Hostname;
// State 0 = OK, State 1 = NOK. Any other value is counted nowhere until its meaning is known.
if (t.State == 0)
{
HourBucket(agg.OkTestsByBankHour, bank)[h]++;
HourBucket(agg.OkTestsByHostHour, host)[h]++;
}
else if (t.State == 1)
{
HourBucket(agg.NokTestsByBankHour, bank)[h]++;
HourBucket(agg.NokTestsByHostHour, host)[h]++;
}
if (!agg.LastTestByHost.TryGetValue(host, out var last) || t.DateEnd >= last.DateEnd)
{
agg.LastTestByHost[host] = new LiveLastTest
{
DateEnd = t.DateEnd,
State = t.State ?? 0,
Type = t.Type,
Counterpart1 = t.Counterpart1,
Object = t.Object,
Ref = t.Ref,
Bank = t.Bank
};
}
}

// Aggregated rows plus the live count: for each machine, reference and hour the bigger of the two wins, so a number never goes down.
 private static void MergeLiveOutput(LiveSnapshot snap, PlantState state, List<LiveOutputRow> live)
 {
 var merged = state.AggRows.Select(r => new LiveProductionRow
 {
 Date = r.Date, Hour = r.Hour, Hostname = r.Hostname, Bank = r.Bank, Ref = r.Ref, TotalQty = r.TotalQty
 }).ToList();
 var hostBank = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
 foreach (var r in state.AggRows.OrderBy(r => r.Date).ThenBy(r => r.Hour))
 {
 if (!string.IsNullOrWhiteSpace(r.Hostname) && !string.IsNullOrWhiteSpace(r.Bank))
 hostBank[r.Hostname] = r.Bank;
 }
 foreach (var l in live)
 {
 if (string.IsNullOrWhiteSpace(l.Hostname) || l.Qty <= 0)
 continue;
 var same = merged.Where(r => r.Date.Date == l.Date.Date && r.Hour == l.Hour
 && string.Equals(r.Hostname, l.Hostname, StringComparison.OrdinalIgnoreCase)
 && string.Equals(r.Ref ?? "", l.Ref ?? "", StringComparison.OrdinalIgnoreCase)).ToList();
 var have = same.Sum(r => r.TotalQty);
 if (l.Qty <= have)
 continue;
 if (same.Count > 0)
 {
 same.OrderByDescending(r => r.TotalQty).First().TotalQty += l.Qty - have;
 }
 else if (hostBank.TryGetValue(l.Hostname, out var bank))
 {
 merged.Add(new LiveProductionRow
 {
 Date = l.Date.Date, Hour = l.Hour, Hostname = l.Hostname, Bank = bank, Ref = l.Ref ?? "", TotalQty = l.Qty
 });
 }
 }
 snap.ProductionRows.Clear();
 snap.ProductionRows.AddRange(merged);
 }

 private static void PruneBcDays(LiveSnapshot snap, DateTime day)
{
snap.BcDays.RemoveAll(kv => kv.Key < day.AddDays(-6));
}

private static int[] HourBucket(Dictionary<string, int[]> map, string key)
=> map.TryGetValue(key, out var a) ? a : map[key] = new int[24];

private static int[] TypeHourBucket(Dictionary<string, Dictionary<int, int[]>> map, string key, int type)
{
if (!map.TryGetValue(key, out var byType))
byType = map[key] = new Dictionary<int, int[]>();
return byType.TryGetValue(type, out var a) ? a : byType[type] = new int[24];
}

private static long[] LongHourBucket(Dictionary<string, long[]> map, string key)
=> map.TryGetValue(key, out var a) ? a : map[key] = new long[24];

private sealed class PlantState
{
public SemaphoreSlim Gate { get; } = new SemaphoreSlim(1, 1);
public LiveSnapshot Snapshot { get; set; } = new LiveSnapshot();
public long LastDefectId { get; set; }
public DateTime LastTestEnd { get; set; } = DateTime.MinValue;
public HashSet<long> LastTestEndIds { get; } = new HashSet<long>();
public DateTime LastCorrEnd { get; set; } = DateTime.MinValue;
public HashSet<long> LastCorrEndIds { get; } = new HashSet<long>();
public bool BcBackfilled { get; set; }
public DateTime? LastProductionRefreshLocal { get; set; }
 public DateTime? LastHistoryRefreshLocal { get; set; }
 public DateTime LastHistoryDay { get; set; }
public HashSet<string> KnownHosts { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 public List<LiveProductionRow> AggRows { get; set; } = new List<LiveProductionRow>(); // lv-fresh49
public int Failures { get; set; }
public int SkipCycles { get; set; }
}
}

