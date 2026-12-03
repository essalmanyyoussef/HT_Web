using System.Globalization;

namespace HT_Web.Components.Shared;

// Geometry helpers for DonutChart.
public partial class DonutChart
{
    private const double Cx = 260, Cy = 150, R = 92;
    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
    private static string Pt(double a, double r) => $"{F(Cx + r * Math.Sin(a))},{F(Cy - r * Math.Cos(a))}";

    private string Arc(double a0, double a1)
    {
        int big = (a1 - a0) > Math.PI ? 1 : 0;
        double r2 = Donut ? 60 : 0;
        if (!Donut) return $"M{Cx},{Cy} L{Pt(a0, R)} A{R},{R} 0 {big} 1 {Pt(a1, R)} Z";
        return $"M{Pt(a0, R)} A{R},{R} 0 {big} 1 {Pt(a1, R)} " +
               $"L{Pt(a1, r2)} A{r2},{r2} 0 {big} 0 {Pt(a0, r2)} Z";
    }

    // Spread the label heights on one side so nothing overlaps (34 px per label).
    private static List<double> Spread(List<double> ys)
    {
        for (int pass = 0; pass < 60; pass++)
        {
            for (int k = 1; k < ys.Count; k++)
            {
                double over = 34 - (ys[k] - ys[k - 1]);
                if (over > 0) { ys[k] += over / 2; ys[k - 1] -= over / 2; }
            }
            for (int k = 0; k < ys.Count; k++)
                ys[k] = Math.Min(Math.Max(ys[k], 16 + 34 * k), 284 - 34 * (ys.Count - 1 - k));
        }
        return ys;
    }
}
