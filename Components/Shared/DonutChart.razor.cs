using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace HT_Web.Components.Shared;

// Flat donut / pie with outside labels and leader lines. Pure SVG, no JS.
public partial class DonutChart
{
    [Parameter] public string[] Labels { get; set; } = Array.Empty<string>();
    [Parameter] public double[] Values { get; set; } = Array.Empty<double>();
    [Parameter] public string[]? Colors { get; set; }
    [Parameter] public bool Bare { get; set; }
    [Parameter] public bool Donut { get; set; } = true;

    private double _total;

    private sealed record Slice(string Path, string Color, string Name, string Qty, string Pct,
        string Leader, double Tx, double Ty, bool Right, string Dot);

    private List<Slice> Build()
 {
 var res = new List<Slice>();
 int n = Math.Min(Labels.Length, Values.Length);
 _total = Values.Take(n).Where(v => v > 0).Sum();
 if (_total <= 0) return res;
 var idx = Enumerable.Range(0, n).Where(i => Values[i] > 0).ToList();
 double off = idx.Count >= 6 ? ChooseOffset(idx) : 0;
 var mids = new List<(int I, double A, bool Right, double Y)>();
 var paths = new Dictionary<int, string>();
 double acc = 0;
 foreach (int i in idx)
 {
 double frac = Values[i] / _total;
 double a0 = off + acc * 2 * Math.PI;
 double a1 = frac > 0.9999 ? a0 + 2 * Math.PI - 0.001 : off + (acc + frac) * 2 * Math.PI;
 paths[i] = Arc(a0, a1);
 double am = off + (acc + frac / 2) * 2 * Math.PI;
 acc += frac;
 mids.Add((i, am, Math.Sin(am) >= 0, Cy - (R + 22) * Math.Cos(am)));
 }
 foreach (var right in new[] { true, false })
 {
 var side = mids.Where(m => m.Right == right).OrderBy(m => m.Y).ToList();
 var ys = Spread(side.Select(m => m.Y).ToList());
 for (int k = 0; k < side.Count; k++)
 {
 var s = side[k];
 double ex = right ? Cx + R + 34 : Cx - R - 34, tx = right ? ex + 8 : ex - 8;
 string y = F(ys[k]);
 string leader = $"{Pt(s.A, R - 6)} {Pt(s.A, R + 12)} {F(ex)},{y} {F(tx + (right ? -2 : 2))},{y}";
 string name = Labels[s.I].Length > 16 ? Labels[s.I].Substring(0, 15) + "..." : Labels[s.I];
 res.Add(new Slice(paths[s.I], SliceColor(s.I), name,
 Values[s.I].ToString("N0"), (Values[s.I] / _total * 100).ToString("0.0") + "%",
 leader, tx, ys[k], right, Pt(s.A, R - 6)));
 }
 }
 return res;
 }

 // Turns the ring so about half of the labels land on each side and the leader lines stay short.
 private double ChooseOffset(List<int> idx)
 {
 double best = 0, bestScore = double.MaxValue;
 for (int step = 0; step < 120; step++)
 {
 int deg = (step % 2 == 0 ? 1 : -1) * ((step + 1) / 2) * 3;
 double off = deg * Math.PI / 180.0;
 double acc = 0;
 var r = new List<double>(); var l = new List<double>();
 foreach (int i in idx)
 {
 double frac = Values[i] / _total;
 double am = off + (acc + frac / 2) * 2 * Math.PI;
 acc += frac;
 double y = Cy - (R + 22) * Math.Cos(am);
 if (Math.Sin(am) >= 0) r.Add(y); else l.Add(y);
 }
 double disp = 0;
 foreach (var side in new[] { r, l })
 {
 var o = side.OrderBy(v => v).ToList();
 var sp = Spread(new List<double>(o));
 for (int k = 0; k < o.Count; k++) disp += Math.Abs(sp[k] - o[k]);
 }
 double score = Math.Abs(r.Count - l.Count) * 10000 + disp;
 if (score < bestScore - 0.001) { bestScore = score; best = off; }
 }
 return best;
 }

 

    private string SliceColor(int i) =>
        Colors is { Length: > 0 } c && i < c.Length ? c[i] : ChartTheme.Palette[i % ChartTheme.Palette.Length];
}
