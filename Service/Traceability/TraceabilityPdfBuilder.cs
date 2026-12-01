using System.Globalization;
using System.Net;
using System.Text;
using HT_Web.Models.Traceability;

namespace HT_Web.Services.Traceability;

public static class TraceabilityPdfBuilder
{
    private static readonly string[] ChartPalette =
    {
        "#DC2626", "#F59E0B", "#2563EB", "#7C3AED", "#10B981",
        "#0891B2", "#DB2777", "#4F46E5", "#0D9488", "#475569"
    };

    public static string BuildCertificateHtml(
        string site,
        string searchValue,
        bool isFinalLabel,
        string userName,
        HarnessInformation? info,
        List<TraceabilityRecord> history,
        List<SolvedErrorRecord> errors,
        string? webRootPath = null)
    {
        string E(string? val) => WebUtility.HtmlEncode(val ?? string.Empty);

        var logoDataUri = TryLoadLogoBase64(webRootPath);
        var isPass = errors.Count == 0;
        var statusBg = isPass ? "#10B981" : "#DC2626";
        var statusText = isPass
            ? "STATUS: CONFORMANT (PASS)"
            : $"STATUS: DEFECTS DETECTED ({errors.Count} ERROR(S))";

        var certId = $"CERT-{site.ToUpperInvariant()}-{DateTime.Now:yyyyMMdd-HHmmss}";
        var firstTest = history.Count > 0 ? history.Min(x => x.TestDate).ToString("dd/MM/yyyy HH:mm") : "-";
        var lastTest = history.Count > 0 ? history.Max(x => x.TestDate).ToString("dd/MM/yyyy HH:mm") : "-";
        var reworkCount = history.Count(x => IsReworked(x.Reworked));
        var totalFixTime = errors.Sum(x => x.TimeU);

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'/>");
        sb.AppendLine($"<title>Traceability_{E(searchValue)}_{DateTime.Now:yyyyMMdd_HHmm}</title>");
        sb.AppendLine(@"<style>
            @page { size: A3 landscape; margin: 10mm; }
            body { font-family: 'Segoe UI', Arial, sans-serif; color: #0F172A; margin: 0; font-size: 11px; }
            .header { display: flex; justify-content: space-between; align-items: center; background: #0A2540; color: #FFF; padding: 14px 18px; border-radius: 10px; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            .brand-left { display: flex; align-items: center; gap: 14px; }
            .logo-box { background: #FFFFFF; padding: 5px; border-radius: 10px; width: 48px; height: 48px; display: flex; align-items: center; justify-content: center; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            .logo-box img { max-width: 100%; max-height: 100%; object-fit: contain; }
            .header h1 { margin: 0; font-size: 18px; letter-spacing: -0.01em; }
            .header .sub { font-size: 11px; color: #CBD5E1; margin-top: 2px; }
            .meta-right { text-align: right; font-size: 11px; line-height: 1.5; }
            .status-bar { margin-top: 12px; padding: 10px 16px; border-radius: 8px; color: #FFF; font-weight: 700; display: flex; justify-content: space-between; align-items: center; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            .kpi-strip { display: flex; flex-wrap: wrap; gap: 8px; margin: 12px 0; }
            .kpi-pill { padding: 6px 12px; border-radius: 8px; border: 1px solid #CBD5E1; background: #F8FAFC; font-size: 11px; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            h2 { font-size: 13px; color: #0A2540; margin: 16px 0 6px 0; border-bottom: 2px solid #0066CC; padding-bottom: 4px; }
            table { width: 100%; border-collapse: collapse; margin-bottom: 12px; font-size: 10px; }
            thead { display: table-header-group; }
            tr { page-break-inside: avoid; }
            th { background: #F1F5F9; color: #0F172A; text-align: left; padding: 6px 5px; border: 1px solid #CBD5E1; font-weight: 700; text-transform: uppercase; font-size: 9px; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            td { padding: 5px; border: 1px solid #E2E8F0; vertical-align: top; }
            tbody tr:nth-child(even) { background: #F8FAFC; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            .badge { display: inline-block; padding: 2px 6px; border-radius: 999px; font-weight: 700; font-size: 9px; color: #FFF; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            .mono { font-family: Consolas, monospace; }
            .chart-card { margin-top: 14px; padding: 16px 20px; border-radius: 12px; border: 1px solid #CBD5E1; background: #F8FAFC; page-break-inside: avoid; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            .chart-flex { display: flex; align-items: center; gap: 28px; flex-wrap: wrap; }
            .legend-grid { flex: 1; min-width: 320px; display: grid; grid-template-columns: repeat(auto-fill, minmax(230px, 1fr)); gap: 10px; }
            .legend-item { background: #FFFFFF; border: 1px solid #E2E8F0; border-radius: 10px; padding: 8px 12px; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            .legend-top { display: flex; justify-content: space-between; align-items: center; margin-bottom: 5px; }
            .legend-name { display: flex; align-items: center; gap: 7px; font-weight: 700; font-size: 11px; color: #0F172A; }
            .dot { width: 10px; height: 10px; border-radius: 50%; display: inline-block; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            .bar-track { width: 100%; height: 6px; background: #E2E8F0; border-radius: 999px; overflow: hidden; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            .bar-fill { height: 100%; border-radius: 999px; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
            .signoff-grid { display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px; margin-top: 16px; page-break-inside: avoid; }
            .signoff-box { border: 1px solid #CBD5E1; border-radius: 8px; padding: 10px 12px; background: #FFFFFF; min-height: 48px; }
            .signoff-label { font-size: 9px; font-weight: 700; text-transform: uppercase; color: #64748B; margin-bottom: 6px; }
            .footer { margin-top: 14px; padding-top: 8px; border-top: 1px solid #CBD5E1; display: flex; justify-content: space-between; font-size: 10px; color: #64748B; }
        </style></head><body>");

        // Header with Embedded Company Logo + Certificate ID
        var logoHtml = !string.IsNullOrEmpty(logoDataUri)
            ? $"<div class='logo-box'><img src='{logoDataUri}' alt='SEWS-E' /></div>"
            : string.Empty;

        sb.AppendLine($@"<div class='header'>
            <div class='brand-left'>
                {logoHtml}
                <div>
                    <h1>SEWS-E Harness Traceability System</h1>
                    <div class='sub'>Official Traceability Certificate • Developed by Central Electrical Test Team</div>
                </div>
            </div>
            <div class='meta-right'>
                <div><strong>Cert ID:</strong> <span class='mono'>{E(certId)}</span> | <strong>Site:</strong> {E(site)}</div>
                <div><strong>{(isFinalLabel ? "Final Label" : "Travel Ticket")}:</strong> <span class='mono'>{E(searchValue)}</span></div>
                <div><strong>User:</strong> {E(userName)} | <strong>Generated:</strong> {DateTime.Now:dd/MM/yyyy HH:mm:ss}</div>
            </div>
        </div>");

        // Status Bar
        var familyMeta = info is not null
            ? $"Customer: {E(info.Customer)} | Project: {E(info.Project)} | Family: {E(info.Family)} | Line: {E(info.Line)}"
            : string.Empty;
        sb.AppendLine($@"<div class='status-bar' style='background: {statusBg};'>
            <span>{E(statusText)}</span>
            <span style='font-weight: 400; font-size: 11px;'>{familyMeta}</span>
        </div>");

        // Summary KPI Strip
        sb.AppendLine("<div class='kpi-strip'>");
        sb.AppendLine($"<div class='kpi-pill'><strong>Process Steps:</strong> {history.Count}</div>");
        sb.AppendLine($"<div class='kpi-pill'><strong>Total Defects:</strong> {errors.Count}</div>");
        sb.AppendLine($"<div class='kpi-pill'><strong>Reworked Steps:</strong> {reworkCount}</div>");
        sb.AppendLine($"<div class='kpi-pill'><strong>First Station:</strong> {E(firstTest)}</div>");
        sb.AppendLine($"<div class='kpi-pill'><strong>Last Station:</strong> {E(lastTest)}</div>");
        if (errors.Count > 0)
        {
            sb.AppendLine($"<div class='kpi-pill'><strong>Total Resolution Time:</strong> {totalFixTime}s</div>");
        }
        sb.AppendLine("</div>");

        // Table 1: Process History
        var show3 = history.Any(x => !string.IsNullOrWhiteSpace(x.ThirdTravelTicketLabel));
        var show4 = history.Any(x => !string.IsNullOrWhiteSpace(x.FourthTravelTicketLabel));

        sb.AppendLine($"<h2>1. Process History ({history.Count})</h2>");
        if (history.Count == 0)
        {
            sb.AppendLine("<p>No process history found.</p>");
        }
        else
        {
            sb.AppendLine("<table><thead><tr><th>Reference</th><th>Travel Ticket</th><th>Station</th><th>2nd Label</th>");
            if (show3) sb.AppendLine("<th>3rd Travel Ticket</th>");
            if (show4) sb.AppendLine("<th>4th Travel Ticket</th>");
            sb.AppendLine("<th>Final Label</th><th>Test Date</th><th>Reworked</th><th>Rework ID</th><th>Hostname</th></tr></thead><tbody>");

            foreach (var r in history)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td><strong>{E(r.Reference)}</strong></td>");
                sb.AppendLine($"<td class='mono'>{E(r.TravelTicketLabel)}</td>");
                sb.AppendLine($"<td>{E(r.Station)}</td>");
                sb.AppendLine($"<td>{E(r.SecondLabel)}</td>");
                if (show3) sb.AppendLine($"<td>{E(r.ThirdTravelTicketLabel)}</td>");
                if (show4) sb.AppendLine($"<td>{E(r.FourthTravelTicketLabel)}</td>");
                sb.AppendLine($"<td class='mono'>{E(r.FinalLabel)}</td>");
                sb.AppendLine($"<td>{r.TestDate:dd-MM-yyyy HH:mm:ss}</td>");
                sb.AppendLine($"<td>{E(r.Reworked)}</td>");
                sb.AppendLine($"<td>{E(r.ReworkId)}</td>");
                sb.AppendLine($"<td>{E(r.Hostname)}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        // Table 2: Error Details
        sb.AppendLine($"<h2>2. Error Details ({errors.Count})</h2>");
        if (errors.Count == 0)
        {
            sb.AppendLine("<p style='color: #059669; font-weight: 600;'>No defects recorded for this harness.</p>");
        }
        else
        {
            var showCpv3 = errors.Any(x => !string.IsNullOrWhiteSpace(x.CPV3));
            var showCpv4 = errors.Any(x => !string.IsNullOrWhiteSpace(x.CPV4));
            sb.AppendLine("<table><thead><tr><th>Reference</th><th>Batch</th><th>Travel Ticket</th><th>Worker ID</th><th>Error Type</th><th>TMP 01</th><th>TMP 02</th><th>Object</th><th>Wire 1</th><th>Wire 2</th><th>Way</th><th>Start Date</th><th>End Date</th><th>Time U</th><th>CPV1</th><th>CPV2</th>"
                + (showCpv3 ? "<th>CPV3</th>" : "")
                + (showCpv4 ? "<th>CPV4</th>" : "")
                + "<th>Hostname</th></tr></thead><tbody>");
            foreach (var e in errors)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td><strong>{E(e.Reference)}</strong></td>");
                sb.AppendLine($"<td>{E(e.Batch)}</td>");
                sb.AppendLine($"<td class='mono'>{E(e.TravelTicketLabel)}</td>");
                sb.AppendLine($"<td>{E(e.WorkerId)}</td>");
                sb.AppendLine($"<td><span class='badge' style='background: {GetErrorHex(e.ErrorType)};'>{E(GetErrorLabel(e.ErrorType))}</span></td>");
                sb.AppendLine($"<td>{E(e.Tmp01)}</td>");
                sb.AppendLine($"<td>{E(e.Tmp02)}</td>");
                sb.AppendLine($"<td>{E(e.Object)}</td>");
                sb.AppendLine($"<td>{E(e.Wire1)}</td>");
                sb.AppendLine($"<td>{E(e.Wire2)}</td>");
                sb.AppendLine($"<td>{E(e.Way)}</td>");
                sb.AppendLine($"<td>{e.StartDate:dd-MM-yyyy HH:mm:ss}</td>");
                sb.AppendLine($"<td>{e.EndDate:dd-MM-yyyy HH:mm:ss}</td>");
                sb.AppendLine($"<td>{e.TimeU}</td>");
                sb.AppendLine($"<td>{E(e.CPV1)}</td>");
                sb.AppendLine($"<td>{E(e.CPV2)}</td>");
                if (showCpv3) sb.AppendLine($"<td>{E(e.CPV3)}</td>");
                if (showCpv4) sb.AppendLine($"<td>{E(e.CPV4)}</td>");
                sb.AppendLine($"<td>{E(e.Hostname)}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");

            // Section 3: Bottom Vector SVG Donut/Pie Chart with % Breakdown
            sb.AppendLine("<h2>3. Defect Distribution Analysis (%)</h2>");
            sb.AppendLine(BuildDefectPieChartSection(errors, E));
        }

        // Quality Sign-off Block
        sb.AppendLine($@"<div class='signoff-grid'>
            <div class='signoff-box'>
                <div class='signoff-label'>Prepared By</div>
                <div>{E(userName)}</div>
            </div>
            <div class='signoff-box'>
                <div class='signoff-label'>Quality Verification / Approval</div>
                <div style='color: #94A3B8;'>Name & Signature</div>
            </div>
            <div class='signoff-box'>
                <div class='signoff-label'>Date & Plant Stamp</div>
                <div style='color: #94A3B8;'>{DateTime.Now:dd/MM/yyyy}</div>
            </div>
        </div>");

        // Footer
        sb.AppendLine($@"<div class='footer'>
            <span>SEWS-E Harness Traceability System • Developed by Central Electrical Test Team</span>
            <span>Certificate {E(certId)} • Printed {DateTime.Now:dd/MM/yyyy HH:mm:ss}</span>
        </div>");
        sb.AppendLine("</body></html>");

        return sb.ToString();
    }

    private static string BuildDefectPieChartSection(List<SolvedErrorRecord> errors, Func<string?, string> E)
    {
        var total = errors.Count;
        var groups = errors
            .GroupBy(e => e.ErrorType)
            .Select(g => new
            {
                ErrorType = g.Key,
                Label = GetErrorLabel(g.Key),
                Count = g.Count(),
                Percent = Math.Round(g.Count() * 100.0 / total, 1)
            })
            .OrderByDescending(x => x.Count)
            .ToList();

        var inv = CultureInfo.InvariantCulture;
        const double cx = 110, cy = 110, r = 78;
        var svg = new StringBuilder();
        svg.AppendLine("<svg width='220' height='220' viewBox='0 0 220 220' xmlns='http://www.w3.org/2000/svg'>");

        if (groups.Count == 1)
        {
            var col = ChartPalette[0];
            svg.AppendLine($"<circle cx='110' cy='110' r='78' fill='none' stroke='{col}' stroke-width='36' />");
        }
        else
        {
            double angle = -Math.PI / 2.0;
            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                var sweep = (g.Count / (double)total) * 2.0 * Math.PI;
                var nextAngle = angle + sweep;

                var x1 = cx + r * Math.Cos(angle);
                var y1 = cy + r * Math.Sin(angle);
                var x2 = cx + r * Math.Cos(nextAngle);
                var y2 = cy + r * Math.Sin(nextAngle);
                var largeArc = sweep > Math.PI ? 1 : 0;
                var col = ChartPalette[i % ChartPalette.Length];

                svg.AppendLine(
                    $"<path d='M {x1.ToString("F2", inv)} {y1.ToString("F2", inv)} A {r.ToString("F0", inv)} {r.ToString("F0", inv)} 0 {largeArc} 1 {x2.ToString("F2", inv)} {y2.ToString("F2", inv)}' fill='none' stroke='{col}' stroke-width='36' />");

                angle = nextAngle;
            }
        }

        svg.AppendLine("<circle cx='110' cy='110' r='56' fill='#FFFFFF' />");
        svg.AppendLine($"<text x='110' y='105' text-anchor='middle' font-family='Segoe UI, Arial' font-size='26' font-weight='700' fill='#0A2540'>{total}</text>");
        svg.AppendLine("<text x='110' y='125' text-anchor='middle' font-family='Segoe UI, Arial' font-size='10' font-weight='600' fill='#64748B'>TOTAL DEFECTS</text>");
        svg.AppendLine("</svg>");

        var card = new StringBuilder();
        card.AppendLine("<div class='chart-card'><div class='chart-flex'>");
        card.AppendLine(svg.ToString());
        card.AppendLine("<div class='legend-grid'>");

        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            var col = ChartPalette[i % ChartPalette.Length];
            var pctStr = g.Percent.ToString("0.0", inv);
            card.AppendLine($@"<div class='legend-item'>
                <div class='legend-top'>
                    <span class='legend-name'><span class='dot' style='background: {col};'></span>{E(g.Label)}</span>
                    <span style='font-weight: 700; color: {col};'>{g.Count} ({pctStr}%)</span>
                </div>
                <div class='bar-track'><div class='bar-fill' style='width: {pctStr}%; background: {col};'></div></div>
            </div>");
        }

        card.AppendLine("</div></div></div>");
        return card.ToString();
    }

    private static string? TryLoadLogoBase64(string? webRootPath)
    {
        var candidatePaths = new List<string>();
        if (!string.IsNullOrWhiteSpace(webRootPath))
            candidatePaths.Add(Path.Combine(webRootPath, "images", "sews-e-logo.png"));

        candidatePaths.Add(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "sews-e-logo.png"));
        candidatePaths.Add(Path.Combine(AppContext.BaseDirectory, "wwwroot", "images", "sews-e-logo.png"));

        foreach (var path in candidatePaths)
        {
            try
            {
                if (File.Exists(path))
                {
                    var bytes = File.ReadAllBytes(path);
                    return $"data:image/png;base64,{Convert.ToBase64String(bytes)}";
                }
            }
            catch { }
        }

        return null;
    }

    private static bool IsReworked(object? val)
    {
        if (val is null) return false;
        if (val is bool b) return b;
        var s = val.ToString()?.Trim().ToUpperInvariant();
        return s == "Y" || s == "YES" || s == "TRUE" || s == "1" || s == "OUI";
    }

    private static string GetErrorHex(int t) => t switch
    {
        0 or 2 or 4 or 6 or 9 or 11 => "#DC2626",
        1 or 3 or 5 or 7 or 8 => "#D97706",
        10 => "#2563EB",
        _ => "#475569"
    };

    private static string GetErrorLabel(int t) => t switch
    {
        0 => "Missing Detection (0)",
        1 => "Extra Detection (1)",
        2 => "Missing Connector (2)",
        3 => "Extra Connector (3)",
        4 => "Short Through Diode (4)",
        5 => "Open In Diode (5)",
        6 => "Diode Inverted (6)",
        7 => "Inversion (7)",
        8 => "Possible Inversion (8)",
        9 => "Short-circuit (9)",
        10 => "No Continuity (10)",
        11 => "Bad End (11)",
        _ => $"Type {t}"
    };
}