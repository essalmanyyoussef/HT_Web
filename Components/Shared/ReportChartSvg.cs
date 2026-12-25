using System.Globalization; 
using System.Text; 

namespace HT_Web.Components.Shared; 

// One SVG chart for the report pages: grouped bars, lines, or stacked columns. 
// Pure string building on purpose. MudChart needs an options object that matches the 
// chart type and throws on a mismatch, which used to kill the page when the user 
// switched a chart to Line or Stacked. 
public static class ReportChartSvg 
{ 
public sealed record Series(string Name, string Color, double[] Values); 

public enum Mode { Bar, Line, Stacked } 

public static string Build(IReadOnlyList<Series> series, IReadOnlyList<string> labels, Mode mode, bool showValues = true, int width = 900, int height = 250) 
{ 
var live = series.Where(s => s.Values.Length > 0).ToList(); 
if (live.Count == 0 || labels.Count == 0) return string.Empty; 

int n = labels.Count; 
foreach (var s in live) n = Math.Max(n, s.Values.Length); 

double W = width, H = height, L = 44, R = 8, T = 16, B = 30; 
double plotH = H - T - B; 

double peak = 0; 
for (int i = 0; i < n; i++) 
{ 
if (mode == Mode.Stacked) 
{ 
double sum = 0; 
foreach (var s in live) if (i < s.Values.Length) sum += s.Values[i]; 
peak = Math.Max(peak, sum); 
} 
else 
{ 
foreach (var s in live) if (i < s.Values.Length) peak = Math.Max(peak, s.Values[i]); 
} 
} 
if (peak <= 0) peak = 1; 

double step = NiceStep(peak); 
double top = Math.Max(step, Math.Ceiling(peak * 1.05 / step) * step); 
Func<double, double> Y = v => T + plotH * (1 - v / top); 

var sb = new StringBuilder(); 
sb.Append("<svg viewBox=\"0 0 ").Append(width).Append(" ").Append(height).Append("\" class=\"rc-svg\" role=\"img\" aria-label=\"Chart\">"); 

for (double g = 0; g <= top + 0.1; g += step) 
{ 
sb.Append("<line x1=\"").Append(F(L)).Append("\" x2=\"").Append(F(W - R)) 
.Append("\" y1=\"").Append(F(Y(g))).Append("\" y2=\"").Append(F(Y(g))).Append("\" class=\"rc-grid\"/>"); 
sb.Append("<text x=\"").Append(F(L - 8)).Append("\" y=\"").Append(F(Y(g) + 4)) 
.Append("\" text-anchor=\"end\" class=\"rc-ax\">").Append(Ax(g)).Append("</text>"); 
} 

double pw = (W - L - R) / n; 

if (mode == Mode.Line) 
{ 
foreach (var s in live) 
{ 
sb.Append("<polyline points=\""); 
for (int i = 0; i < s.Values.Length; i++) 
{ 
if (i > 0) sb.Append(' '); 
sb.Append(F(L + i * pw + pw / 2)).Append(',').Append(F(Y(s.Values[i]))); 
} 
sb.Append("\" fill=\"none\" stroke=\"").Append(s.Color) 
.Append("\" stroke-width=\"2.4\" stroke-linejoin=\"round\" stroke-linecap=\"round\"/>"); 
for (int i = 0; i < s.Values.Length; i++) 
sb.Append("<circle cx=\"").Append(F(L + i * pw + pw / 2)).Append("\" cy=\"").Append(F(Y(s.Values[i]))) 
.Append("\" r=\"2.8\" fill=\"").Append(s.Color).Append("\"/>"); 
if (showValues && s.Values.Length > 0) 
{ 
int mi = 0; 
for (int i = 1; i < s.Values.Length; i++) if (s.Values[i] > s.Values[mi]) mi = i; 
sb.Append("<text x=\"").Append(F(L + mi * pw + pw / 2)).Append("\" y=\"").Append(F(Y(s.Values[mi]) - 8)) 
.Append("\" text-anchor=\"middle\" class=\"rc-val\">").Append(N(s.Values[mi])).Append("</text>"); 
} 
} 
} 
else if (mode == Mode.Stacked) 
{ 
double bw = Math.Min(pw * 0.5, 26); 
for (int i = 0; i < n; i++) 
{ 
double cx = L + i * pw + pw / 2, acc = 0; 
foreach (var s in live) 
{ 
double v = i < s.Values.Length ? s.Values[i] : 0; 
if (v <= 0) continue; 
double y0 = Y(acc), y1 = Y(acc + v); 
sb.Append("<rect x=\"").Append(F(cx - bw / 2)).Append("\" y=\"").Append(F(y1)) 
.Append("\" width=\"").Append(F(bw)).Append("\" height=\"").Append(F(y0 - y1)) 
.Append("\" rx=\"3\" fill=\"").Append(s.Color).Append("\"/>"); 
acc += v; 
} 
if (showValues && acc > 0 && (i % 2 == 0 || Math.Abs(acc - peak) < 0.0001)) 
sb.Append("<text x=\"").Append(F(cx)).Append("\" y=\"").Append(F(Y(acc) - 5)) 
.Append("\" text-anchor=\"middle\" class=\"rc-val\">").Append(N(acc)).Append("</text>"); 
} 
} 
else 
{ 
double bw = Math.Min(pw * 0.34, 22); 
double total = live.Count * bw + (live.Count - 1) * 2; 
for (int i = 0; i < n; i++) 
{ 
double cx = L + i * pw + pw / 2; 
double x0 = cx - total / 2; 
for (int k = 0; k < live.Count; k++) 
{ 
var s = live[k]; 
double v = i < s.Values.Length ? s.Values[i] : 0; 
if (v > 0) 
{ 
double y = Y(v); 
sb.Append("<rect x=\"").Append(F(x0 + k * (bw + 2))).Append("\" y=\"").Append(F(y)) 
.Append("\" width=\"").Append(F(bw)).Append("\" height=\"").Append(F(H - B - y)) 
.Append("\" rx=\"3\" fill=\"").Append(s.Color).Append("\"/>"); 
} 
} 
if (showValues && live.Count > 0 && i < live[0].Values.Length && live[0].Values[i] > 0 
&& (i % 2 == 0 || Math.Abs(live[0].Values[i] - peak) < 0.0001)) 
{ 
sb.Append("<text x=\"").Append(F(x0 + bw / 2)).Append("\" y=\"").Append(F(Y(live[0].Values[i]) - 5)) 
.Append("\" text-anchor=\"middle\" class=\"rc-val\">").Append(N(live[0].Values[i])).Append("</text>"); 
} 
} 
} 

int every = n <= 16 ? 1 : 2; 
for (int i = 0; i < n; i += every) 
{ 
if (i >= labels.Count) break; 
sb.Append("<text x=\"").Append(F(L + i * pw + pw / 2)).Append("\" y=\"").Append(F(H - B + 16)) 
.Append("\" text-anchor=\"middle\" class=\"rc-ax\">").Append(Esc(labels[i])).Append("</text>"); 
} 

sb.Append("</svg>"); 
return sb.ToString(); 
} 

private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture); 
private static string N(double v) => v.ToString("N0", CultureInfo.InvariantCulture); 
private static string Ax(double v) => v >= 1000 
? (v / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k" 
: v.ToString("0", CultureInfo.InvariantCulture); 

private static double NiceStep(double max) 
{ 
foreach (var s in new double[] { 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000, 50000, 100000 }) 
if (max / s <= 4) return s; 
return 100000; 
} 

private static string Esc(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"); 
} 