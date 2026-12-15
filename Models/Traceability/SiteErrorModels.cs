namespace HT_Web.Models.Traceability;

// One row of the daily defect totals for a station, bank and defect location.
public sealed class SiteErrorRow
{
public DateTime Date { get; set; }
public int Type { get; set; }
public string Hostname { get; set; } = string.Empty;
public string Bank { get; set; } = string.Empty;
public string? Counterpart1 { get; set; }
public string? Counterpart2 { get; set; }
public int EntryCount { get; set; }
public long TotalTimeU { get; set; }

// Filled by SiteErrorBank.Prepare.
public bool Mapped { get; set; }
public string Customer { get; set; } = string.Empty;
public string Project { get; set; } = string.Empty;
public string Family { get; set; } = string.Empty;
public string Line { get; set; } = string.Empty;
}

// Bank name rules for the Site Errors page. Same rules as the Production page.
// A bank that does not follow CUSTOMER_PROJECT_FAMILY_LINE is "unmapped": it stays in the numbers
// and is listed in its own section.
public static class SiteErrorBank
{
public static void Prepare(SiteErrorRow row)
{
row.Hostname = (row.Hostname ?? string.Empty).Trim();
row.Bank = (row.Bank ?? string.Empty).Trim();
row.Counterpart1 = NullIfEmpty(row.Counterpart1);
row.Counterpart2 = NullIfEmpty(row.Counterpart2);
row.Mapped = false;
row.Customer = row.Project = row.Family = row.Line = string.Empty;
if (string.IsNullOrWhiteSpace(row.Bank)) return;

var parts = row.Bank.Split('_', StringSplitOptions.RemoveEmptyEntries);
if (parts.Length < 3) return;

var core = parts[^1].Equals("ET", StringComparison.OrdinalIgnoreCase) ? parts[..^1] : parts;
if (core.Length < 2) return;

var code = core[0].ToUpperInvariant();
row.Customer = code switch
{
"PSA" or "STL" => "STELLANTIS",
"TYT" or "TOY" or "TYTA" => "TOYOTA",
"SUZ" => "SUZUKI",
"RNLT" or "RENA" or "RSA" or "RNL" or "RNT" => "RENAULT",
"NIS" or "NISS" or "NSN" => "NISSAN",
_ => code
};

if (core.Length >= 4 && core[^1].StartsWith("L", StringComparison.OrdinalIgnoreCase))
{
row.Project = core[1];
row.Family = string.Join("_", core[2..^1]);
row.Line = core[^1].ToUpperInvariant();
}
else if (core.Length == 3)
{
row.Project = core[1];
row.Family = core[2];
row.Line = "L1";
}
else
{
row.Project = core[1];
row.Family = "Standard";
row.Line = "L1";
}
row.Mapped = true;
}

private static string? NullIfEmpty(string? s)
=> string.IsNullOrWhiteSpace(s) || s.Trim().Equals("NULL", StringComparison.OrdinalIgnoreCase) ? null : s;
}

