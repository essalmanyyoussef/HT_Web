namespace HT_Web.Services.Traceability;

public class VisionReportService
{
    private static readonly Dictionary<string, string> VisionBasePaths = new(StringComparer.OrdinalIgnoreCase)
    {
        { "MOKE", @"\\mokebks001\ETArchive$" },
        { "MOAS", @"\\moasvcs001\ETArchive$" },
        { "MOMZ", @"\\mofzbks001\ETArchive$" },
        { "MOAA", @"\\moaabks001\ETArchive$" },
        { "MOSK", @"\\moskvcs001\ETArchive$" },
        { "TNMO", @"\\tnmobks001\ETArchive$" },
         { "ESPS", @"\\egpsbks001\ETArchive$" },
 { "EGPS", @"\\egpsbks001\ETArchive$" },
 { "RODV", @"\\rodvbks001\ETArchive$" },
        { "ESSO", @"\\egpsbks001\ETArchive$" },
        { "ROAI", @"\\roaibks001\ETArchive$" }
    };

    public (string? FilePath, string? ErrorMessage) FindVisionReport(string? rawHostname, DateTime visionDatetime)
    {
        if (string.IsNullOrWhiteSpace(rawHostname))
            return (null, "Hostname is missing for this Vision station.");

        var hostnames = rawHostname
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        string? lastError = null;

        foreach (var hostname in hostnames)
        {
            var result = FindForSingleHost(hostname, visionDatetime);
            if (!string.IsNullOrWhiteSpace(result.FilePath))
                return result;

            lastError = result.ErrorMessage;
        }

        return (null, lastError ?? "The PDF report does not exist.");
    }

    private static (string? FilePath, string? ErrorMessage) FindForSingleHost(string visionHostname, DateTime visionDatetime)
    {
        try
        {
            string? basePath = null;
            foreach (var kvp in VisionBasePaths)
            {
                if (visionHostname.StartsWith(kvp.Key, StringComparison.OrdinalIgnoreCase))
                {
                    basePath = kvp.Value;
                    break;
                }
            }

            if (basePath is null)
                return (null, $"Unknown Vision hostname prefix: {visionHostname}");

            if (!Directory.Exists(basePath))
                return (null, $"Archive share is not accessible: {basePath}");

            
 return FindInBase(basePath, visionHostname, visionDatetime);
 }
 catch (Exception ex)
 {
 return (null, $"Vision report error: {ex.Message}");
 }
 }

 // Looks inside one archive share. Every folder that starts with the hostname and every folder
 // whose name contains "validation" is tried (the exact VALIDATION_REPORT folder first), because
 // an archive can keep an old folder such as "VALIDATION REPORTS" next to the live one.
 internal static (string? FilePath, string? ErrorMessage) FindInBase(string basePath, string visionHostname, DateTime visionDatetime)
 {
 try
 {
 string[] machineFolders = Directory.GetDirectories(basePath, visionHostname + "*");
 if (machineFolders.Length == 0)
 return (null, $"No folder found starting with: {visionHostname} in {basePath}");

 var validationFolders = machineFolders
 .SelectMany(m => Directory.GetDirectories(m))
 .Where(d => Path.GetFileName(d).Contains("validation", StringComparison.OrdinalIgnoreCase))
 .OrderBy(d =>
 {
 var name = Path.GetFileName(d);
 if (name.Equals("VALIDATION_REPORT", StringComparison.OrdinalIgnoreCase)) return 0;
 return name.Contains("report", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
 })
 .ThenByDescending(d => Directory.GetLastWriteTime(d))
 .ToList();

 if (validationFolders.Count == 0)
 return (null, $"No validation folder found in: {string.Join(", ", machineFolders)}");

 string yearMonth = $"{visionDatetime:yyyy_MM}";
 string dayString = visionDatetime.Day.ToString("00");
 string dayFull = $"{visionDatetime:yyyyMMdd}";
 string dayFullUnderscore = $"{visionDatetime:yyyy_MM_dd}";
 string dayFullDash = $"{visionDatetime:yyyy-MM-dd}";
 var problems = new List<string>();
 bool monthFound = false;

 foreach (var validationPath in validationFolders)
 {
 string monthPath = Path.Combine(validationPath, yearMonth);
 if (!Directory.Exists(monthPath))
 {
 problems.Add($"no {yearMonth} folder in {validationPath}");
 continue;
 }

 monthFound = true;
 var (file, problem) = FindPdfInMonth(monthPath, dayString, dayFull, dayFullUnderscore, dayFullDash, visionDatetime);
 if (file is not null)
 return (file, null);
 problems.Add(problem!);
 }

 if (!monthFound)
 {
 // Last resort: the nearest Year_Month folder of the best validation folder.
 var best = validationFolders[0];
 string? nearest = Directory.GetDirectories(best)
 .OrderBy(f =>
                    {
                        string digits = Path.GetFileName(f).Replace("_", "");
                        return int.TryParse(digits, out int val)
                            ? Math.Abs(val - (visionDatetime.Year * 100 + visionDatetime.Month))
                            : int.MaxValue;
                    })
                    .FirstOrDefault();

            
 if (nearest is not null)
 {
 var (file, problem) = FindPdfInMonth(nearest, dayString, dayFull, dayFullUnderscore, dayFullDash, visionDatetime);
 if (file is not null)
 return (file, null);
 problems.Add(problem!);
 }
 }

 return (null, "The PDF report does not exist: " + string.Join("; ", problems));
 }
        catch (Exception ex)
        {
            return (null, $"Vision report error: {ex.Message}");
         }
 }

 private static (string? File, string? Problem) FindPdfInMonth(
 string monthPath, string dayString, string dayFull, string dayFullUnderscore, string dayFullDash, DateTime visionDatetime)
 {
 string? dayFolder = Directory.GetDirectories(monthPath)
 .Where(f =>
 {
 var n = Path.GetFileName(f);
 return n.Equals(dayFull, StringComparison.OrdinalIgnoreCase)
 || n.Equals(dayFullUnderscore, StringComparison.OrdinalIgnoreCase)
 || n.Equals(dayFullDash, StringComparison.OrdinalIgnoreCase)
 || n.EndsWith(dayString, StringComparison.OrdinalIgnoreCase);
 })
 .OrderBy(f => Path.GetFileName(f).Equals(dayFull, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
 .FirstOrDefault();

 if (dayFolder is null)
 return (null, $"no folder for day {dayString} in {monthPath}");

 string[] pdfFiles = Directory.GetFiles(dayFolder, "*.pdf");
 if (pdfFiles.Length == 0)
 return (null, $"no PDF in {dayFolder}");

 // File names start with the time: yyyyMMddHHmmss_Reference.pdf. Use it when present,
 // because the file's Date modified can be shifted (copy, time zone).
 var items = pdfFiles
 .Select(f => (Path: f, Time: TimeFromName(f) ?? File.GetLastWriteTime(f)))
 .ToList();

 var before = items
 .Where(x => x.Time <= visionDatetime)
 .OrderBy(x => visionDatetime - x.Time)
 .FirstOrDefault();

 if (before.Path is not null)
 return (before.Path, null);

 var nearest = items
 .OrderBy(x => Math.Abs((x.Time - visionDatetime).Ticks))
 .FirstOrDefault();

 return nearest.Path is not null
 ? (nearest.Path, null)
 : (null, $"no suitable PDF in {dayFolder}");
 }

 private static DateTime? TimeFromName(string path)
 {
 var name = Path.GetFileName(path);
 if (name.Length >= 14
 && DateTime.TryParseExact(name.Substring(0, 14), "yyyyMMddHHmmss",
 System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t))
 return t;
 return null;
 }
}
