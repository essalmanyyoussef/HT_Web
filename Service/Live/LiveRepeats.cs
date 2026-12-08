using HT_Web.Models.Live; 

namespace HT_Web.Services.Live; 

// Repeating issues: the same pair showing up again and again in one shift. 
// Type 0 / 1 (Missing / Extra Detection): pair = Counterpart1 + Object. 
// Type 10 (No Continuity): pair = the two contacts with their cavities (CPV1 + CPV2), or Counterpart1 + Counterpart2 when CPV is empty. 
// Counts are kept per hour so the page can add up any shift window. Memory is capped. 
public static class LiveRepeats 
{ 
public const int MaxKeys = 20000; 
private const char Sep = '\u001F'; 
private const int MaxLen = 40; 

public static bool Tracks(int type) => type == 0 || type == 1 || type == 10; 

private static string Clean(string? s) 
{ 
if (string.IsNullOrWhiteSpace(s)) return ""; 
s = s.Trim(); 
return s.Length > MaxLen ? s.Substring(0, MaxLen) : s; 
} 

public static void Add(LiveDayAgg agg, string bank, int hour, int type, string? counterpart1, string? counterpart2, string? obj, string? cpv1, string? cpv2) 
{ 
if (!Tracks(type) || hour < 0 || hour > 23) return; 
var c1 = Clean(counterpart1); var c2 = Clean(counterpart2); var o = Clean(obj); 
var v1 = Clean(cpv1); var v2 = Clean(cpv2); 
string a, b; 
if (type == 10) 
{ 
if (v1.Length > 0 || v2.Length > 0) { a = v1; b = v2; } else { a = c1; b = c2; } 
o = ""; 
} 
else 
{ 
a = c1; b = o; c2 = ""; v1 = ""; v2 = ""; 
} 
if (a.Length == 0 && b.Length == 0) return; 
var pair = a + Sep + b; 
var key = type.ToString() + Sep + bank + Sep + pair; 
if (!agg.RepeatBuckets.TryGetValue(key, out var bk)) 
{ 
if (agg.RepeatBuckets.Count >= MaxKeys) { agg.RepeatKeysDropped++; return; } 
bk = new LiveRepeatBucket { Type = type, Bank = bank, Pair = pair, C1 = c1, C2 = c2, Object = o, Cpv1 = v1, Cpv2 = v2 }; 
agg.RepeatBuckets[key] = bk; 
} 
bk.Hours[hour]++; 
} 

// Cavity text after the last '@' in a CPV value, e.g. "CON01@03" gives "03". 
private static string Side(string name, string cpv) 
{ 
var cav = ""; 
var at = cpv.LastIndexOf('@'); 
if (at >= 0) 
{ 
cav = cpv.Substring(at + 1).Trim(); 
if (name.Length == 0) name = cpv.Substring(0, at).Trim(); 
} 
if (name.Length == 0) name = cpv; 
if (cav.Length == 0) return name; 
if (cav.Equals("XX", StringComparison.OrdinalIgnoreCase)) return name + " splice"; 
return name + " cav " + cav; 
} 

private static string Label(LiveRepeatBucket b) 
{ 
if (b.Type == 10) 
{ 
var l = Side(b.C1, b.Cpv1); var r = Side(b.C2, b.Cpv2); 
return l.Length > 0 && r.Length > 0 ? l + " + " + r : l + r; 
} 
return b.Object.Length > 0 ? b.C1 + " + " + b.Object : b.C1; 
} 

private sealed class Pair { public string Label = ""; public int Count; } 
private sealed class Cp { public int Total; public Dictionary<string, int> Partners = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); } 

// typeTotals = defects of each type in the same window and filter (the "Top defects" numbers). 
public static Dictionary<int, LiveRepeatInfo> Compute(LiveDayAgg agg, Func<string, bool> match, Func<int, bool> hourIn, IReadOnlyDictionary<int, int> typeTotals) 
{ 
var res = new Dictionary<int, LiveRepeatInfo>(); 
var pairs = new Dictionary<int, Dictionary<string, Pair>>(); 
var cps = new Dictionary<int, Dictionary<string, Cp>>(); 
foreach (var bk in agg.RepeatBuckets.Values) 
{ 
if (!match(bk.Bank)) continue; 
var n = 0; 
for (var h = 0; h < 24; h++) if (hourIn(h)) n += bk.Hours[h]; 
if (n == 0) continue; 
if (!pairs.TryGetValue(bk.Type, out var pd)) { pd = new Dictionary<string, Pair>(StringComparer.OrdinalIgnoreCase); pairs[bk.Type] = pd; } 
if (!pd.TryGetValue(bk.Pair, out var p)) { p = new Pair { Label = Label(bk) }; pd[bk.Pair] = p; } 
p.Count += n; 
if (bk.Type == 1) continue; 
if (!cps.TryGetValue(bk.Type, out var cd)) { cd = new Dictionary<string, Cp>(StringComparer.OrdinalIgnoreCase); cps[bk.Type] = cd; } 
if (bk.Type == 0) AddCp(cd, bk.C1, bk.Object, n); 
else { AddCp(cd, bk.C1, bk.C2, n); AddCp(cd, bk.C2, bk.C1, n); } 
} 
foreach (var kv in pairs) 
{ 
var type = kv.Key; 
var total = typeTotals.TryGetValue(type, out var tt) ? tt : 0; 
var info = new LiveRepeatInfo(); 
var minPair = Math.Max(5.0, 0.02 * total); 
var top = kv.Value.Values.Where(x => x.Count >= minPair).OrderByDescending(x => x.Count).ThenBy(x => x.Label, StringComparer.Ordinal).FirstOrDefault(); 
if (top != null) { info.PairLabel = top.Label; info.PairCount = top.Count; } 
if (cps.TryGetValue(type, out var cd)) 
{ 
var minCp = Math.Max(20.0, 0.015 * total); 
var hw = cd.Where(x => x.Key.Length > 0 && x.Value.Total >= minCp && x.Value.Partners.Count >= 3 && x.Value.Partners.Values.Max() < 0.7 * x.Value.Total) 
.OrderByDescending(x => x.Value.Total).ThenBy(x => x.Key, StringComparer.Ordinal).FirstOrDefault(); 
if (hw.Key != null) 
{ 
info.HwName = hw.Key; 
info.HwText = hw.Key + ": " + hw.Value.Partners.Count + (type == 0 ? " objects" : " partners") + ": check hardware"; 
} 
} 
if (info.PairLabel != null || info.HwName != null) res[type] = info; 
} 
return res; 
} 

private static void AddCp(Dictionary<string, Cp> cd, string name, string partner, int n) 
{ 
if (name.Length == 0) return; 
if (!cd.TryGetValue(name, out var c)) { c = new Cp(); cd[name] = c; } 
c.Total += n; 
if (partner.Length > 0) c.Partners[partner] = c.Partners.GetValueOrDefault(partner) + n; 
} 
} 

public sealed class LiveRepeatInfo 
{ 
public string? PairLabel { get; set; } 
public int PairCount { get; set; } 
public string? HwName { get; set; } 
public string? HwText { get; set; } 
} 
