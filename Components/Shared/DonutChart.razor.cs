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
        var mids = new List<(int I, double A, bool Right, double Y)>();
        var paths = new Dictionary<int, string>();
        double acc = 0;
        foreach (int i in Enumerable.Range(0, n).Where(i => Values[i] > 0))
        {
            double frac = Values[i] / _total;
            double a0 = acc * 2 * Math.PI;
            double a1 = frac > 0.9999 ? a0 + 2 * Math.PI - 0.001 : (acc + frac) * 2 * Math.PI;
            paths[i] = Arc(a0, a1);
            double am = (acc + frac / 2) * 2 * Math.PI;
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
                string leader = $"{Pt(s.A, R - 6)} {Pt(s.A, R + 14)} {F(ex)},{y} {F(tx + (right ? -2 : 2))},{y}";
                string name = Labels[s.I].Length > 16 ? Labels[s.I].Substring(0, 15) + "…" : Labels[s.I];
                res.Add(new Slice(paths[s.I], SliceColor(s.I), name,
                    Values[s.I].ToString("N0"), (Values[s.I] / _total * 100).ToString("0.0") + "%",
                    leader, tx, ys[k], right, Pt(s.A, R - 6)));
            }
        }
        return res;
    }

    private string SliceColor(int i) =>
        Colors is { Length: > 0 } c && i < c.Length ? c[i] : ChartTheme.Palette[i % ChartTheme.Palette.Length];
}
