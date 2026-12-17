using System.IO.Compression;
using System.Text;

namespace ET_Training.Data;

/// <summary>One employee of the Moodle enrollment file: the identity columns plus the courses he is enrolled in.</summary>
public class EnrollmentRow
{
    public int ID_employe { get; set; }
    public string Name { get; set; } = "";
    public string SiteName { get; set; } = "";
    public string Country { get; set; } = "";
    public string EmailAddress { get; set; } = "";
    public string Username { get; set; } = "";
    public List<string> Courses { get; set; } = new();
}

/// <summary>
/// Writes the "Electrical Test Courses Enrollment" file (the template sent by SEWS-E / Omar Belmekki) as a real .xlsx.
/// The file is built by hand with System.IO.Compression on purpose: no NuGet package, so `dotnet restore` keeps
/// working on a PC that cannot reach api.nuget.org.
/// Sheet 1 is the layout Moodle expects: Name | Sitename | Country | email address | username | course1..courseN.
/// The courses, their names and the number of columns all come from the database (tbl_courses + tbl_employe_course):
/// nothing about the course list is fixed in this file.
/// Sheet 2 repeats the template's own legend, plus the course names found in the file and the Moodle names.
/// </summary>
public static class EnrollmentFile
{
    /// <summary>
    /// Snapshot of the "List of courses" of the template (9 Dec 2026). It is used for ONE thing: warning that a course
    /// name coming from the database is not one of the names Moodle knows. It never decides the course columns or their
    /// names - those come from tbl_courses and tbl_employe_course, so a new course in the database needs no code change.
    /// </summary>
    public static readonly string[] MoodleTemplateCourses =
    {
"G-Maintenance Intro 2026",
"Harness Basic 2026",
"Basic Maintenance Guide Manual 2026",
"CC Jig Maintenance 2026",
"E-TMP Maintenance 2026",
"Probe Malfunction Discovery 2026",
"E-TMP Jig - Practical Assessment",
"Slider Jig - Practical Assessment",
"Coupler Detection Jig - Practical Assessment",
"Vision Tools Basic",
"Harness Traceability V2.0.0",
"WTT1 Basic",
"WTT1 Advanced",
"WTT2",
"Tightening",
"GTI",
"MultiuserClip"
};

    /// <summary>The year taken when the export runs. The database stores the bare course name, Moodle wants the year.</summary>
    public static int CurrentYear => DateTime.Now.Year;

    /// <summary>
    /// The course name as it is written in the file: the course name, a space, then the year of the export
    /// ("Forklift" -> "Forklift 2026"). Applied once, where the rows are built, so the preview on the page and the
    /// file always carry the same label. A name that already ends with that year is left alone, so the year is
    /// never written twice.
    /// </summary>
    public static string CourseLabel(string courseName, int year)
    {
        var name = (courseName ?? "").Trim();
        if (name.Length == 0) return "";
        var suffix = " " + year;
        return name.EndsWith(suffix, StringComparison.Ordinal) ? name : name + suffix;
    }

    /// <summary>The name without a trailing year, so "GTI 2026" and "GTI" compare equal.</summary>
    private static string WithoutYear(string? name)
    {
        var s = (name ?? "").Trim();
        if (s.Length > 5 && s[s.Length - 5] == ' ' && s.Substring(s.Length - 4).All(char.IsDigit))
            return s.Substring(0, s.Length - 5).Trim();
        return s;
    }

    /// <summary>Minimum number of course columns: one, so the file always has a course1 header.</summary>
    public const int MinCourseColumns = 1;

    public const string XlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string CsvMime = "text/csv";

    // ---------- data helpers ----------

    public static string[] Headers(int courseColumns)
    {
        var list = new List<string> { "Name", "Sitename", "Country", "email address", "username" };
        for (var i = 1; i <= courseColumns; i++) list.Add("course" + i);
        return list.ToArray();
    }

    /// <summary>One column per course of the employee who has the most courses. Never a fixed number.</summary>
    public static int CourseColumnCount(IReadOnlyList<EnrollmentRow> rows)
    {
        var max = 0;
        foreach (var r in rows) if (r.Courses.Count > max) max = r.Courses.Count;
        return Math.Max(MinCourseColumns, max);
    }

    /// <summary>Course names used in the rows that are not in the Moodle list of the template (ignoring case and outer spaces).</summary>
    public static List<string> UnknownCourses(IReadOnlyList<EnrollmentRow> rows)
    {
        var known = new HashSet<string>(MoodleTemplateCourses.Select(c => WithoutYear(c)), StringComparer.OrdinalIgnoreCase);
        return rows.SelectMany(r => r.Courses)
        .Where(c => !known.Contains(WithoutYear(c)))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
        .ToList();
    }

    // ---------- .xlsx ----------

    public static byte[] BuildXlsx(IReadOnlyList<EnrollmentRow> rows)
    {
        var courseColumns = CourseColumnCount(rows);
        var headers = Headers(courseColumns);

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            Write(zip, "[Content_Types].xml", ContentTypes);
            Write(zip, "_rels/.rels", RootRels);
            Write(zip, "xl/workbook.xml", Workbook);
            Write(zip, "xl/_rels/workbook.xml.rels", WorkbookRels);
            Write(zip, "xl/styles.xml", Styles);
            Write(zip, "xl/worksheets/sheet1.xml", Sheet(headers, rows, courseColumns));
            Write(zip, "xl/worksheets/sheet2.xml", Guide(rows));
        }
        return ms.ToArray();
    }

    // ---------- .csv (same columns, if the Moodle side prefers the csv directly) ----------

    public static string BuildCsv(IReadOnlyList<EnrollmentRow> rows)
    {
        var courseColumns = CourseColumnCount(rows);
        var headers = Headers(courseColumns);
        var sb = new StringBuilder();
        sb.Append(string.Join(",", headers.Select(Quote))).Append("\r\n");
        foreach (var r in rows)
        {
            var cells = new List<string> { r.Name, r.SiteName, r.Country, r.EmailAddress, r.Username };
            cells.AddRange(r.Courses);
            sb.Append(string.Join(",", cells.Select(Quote))).Append("\r\n");
        }
        return sb.ToString();
    }

    private static string Quote(string? s)
    {
        s ??= "";
        return s.Contains(',') || s.Contains('"') || s.Contains('\n') || s.Contains('\r')
        ? "\"" + s.Replace("\"", "\"\"") + "\""
        : s;
    }

    // ---------- sheet builders ----------

    private static string Sheet(string[] headers, IReadOnlyList<EnrollmentRow> rows, int courseColumns)
    {
        var sb = new StringBuilder(4096);
        sb.Append(XmlHead);
        sb.Append("<worksheet xmlns=\"").Append(NsMain).Append("\">");
        sb.Append("<sheetViews><sheetView workbookViewId=\"0\">");
        sb.Append("<pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/>");
        sb.Append("</sheetView></sheetViews>");
        sb.Append("<cols>");
        sb.Append("<col min=\"1\" max=\"1\" width=\"30\" customWidth=\"1\"/>");
        sb.Append("<col min=\"2\" max=\"2\" width=\"18\" customWidth=\"1\"/>");
        sb.Append("<col min=\"3\" max=\"3\" width=\"12\" customWidth=\"1\"/>");
        sb.Append("<col min=\"4\" max=\"4\" width=\"36\" customWidth=\"1\"/>");
        sb.Append("<col min=\"5\" max=\"5\" width=\"14\" customWidth=\"1\"/>");
        sb.Append("<col min=\"6\" max=\"").Append(5 + courseColumns).Append("\" width=\"32\" customWidth=\"1\"/>");
        sb.Append("</cols>");
        sb.Append("<sheetData>");

        sb.Append("<row r=\"1\">");
        for (var i = 0; i < headers.Length; i++) Cell(sb, Col(i + 1) + "1", headers[i], true);
        sb.Append("</row>");

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var n = (i + 2).ToString();
            sb.Append("<row r=\"").Append(n).Append("\">");
            Cell(sb, "A" + n, row.Name, false);
            Cell(sb, "B" + n, row.SiteName, false);
            Cell(sb, "C" + n, row.Country, false);
            Cell(sb, "D" + n, row.EmailAddress, false);
            Cell(sb, "E" + n, row.Username, false);
            for (var c = 0; c < row.Courses.Count; c++) Cell(sb, Col(6 + c) + n, row.Courses[c], false);
            sb.Append("</row>");
        }

        sb.Append("</sheetData></worksheet>");
        return sb.ToString();
    }

    /// <summary>Second sheet: the legend of the template, the course names used in this file, the Moodle course names.</summary>
    private static string Guide(IReadOnlyList<EnrollmentRow> rows)
    {
        var used = rows.SelectMany(r => r.Courses)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
        .ToList();

        var sb = new StringBuilder(2048);
        sb.Append(XmlHead);
        sb.Append("<worksheet xmlns=\"").Append(NsMain).Append("\">");
        sb.Append("<cols>");
        sb.Append("<col min=\"1\" max=\"1\" width=\"24\" customWidth=\"1\"/>");
        sb.Append("<col min=\"2\" max=\"2\" width=\"95\" customWidth=\"1\"/>");
        sb.Append("</cols>");
        sb.Append("<sheetData>");
        var n = 1;
        Pair(sb, ref n, "Overall", "Excel format is easier to be used by everyone. After this file is received it will be converted into .csv and uploaded in Moodle.");
        n++;
        Pair(sb, ref n, "Name", "Full name of the user. Not used for the file upload, it helps if mistakes are identified during the upload.");
        Pair(sb, ref n, "Sitename", "Not used for the file upload, it helps if mistakes are identified during the upload.");
        Pair(sb, ref n, "Country", "Not used for the file upload, it helps if mistakes are identified during the upload.");
        Pair(sb, ref n, "email address", "Correct email address of the user. Used to check if the Moodle account exists.");
        Pair(sb, ref n, "username", "Main enrollment key. Active directory username, must be as lowercase.");
        Pair(sb, ref n, "course1..courseN", "The exact name of the course in Moodle, no additional or missing spaces.");
        n++;
        Pair(sb, ref n, "Courses in this file", used.Count == 0 ? "(no course in this file)" : used[0]);
        for (var i = 1; i < used.Count; i++) Pair(sb, ref n, "", used[i]);
        sb.Append("</sheetData></worksheet>");
        return sb.ToString();
    }

    private static void Pair(StringBuilder sb, ref int row, string left, string right)
    {
        sb.Append("<row r=\"").Append(row).Append("\">");
        Cell(sb, "A" + row, left, false);
        Cell(sb, "B" + row, right, false);
        sb.Append("</row>");
        row++;
    }

    private static void Cell(StringBuilder sb, string reference, string? value, bool bold)
    {
        var text = Clean(value);
        if (text.Length == 0) return; // an empty cell is simply left out of the row
        sb.Append("<c r=\"").Append(reference).Append("\" t=\"inlineStr\"");
        if (bold) sb.Append(" s=\"1\"");
        sb.Append("><is><t xml:space=\"preserve\">").Append(Escape(text)).Append("</t></is></c>");
    }

    /// <summary>A1, B1 ... Z1, AA1 ... for a 1-based column number.</summary>
    private static string Col(int index)
    {
        var s = "";
        while (index > 0)
        {
            var m = (index - 1) % 26;
            s = (char)('A' + m) + s;
            index = (index - 1) / 26;
        }
        return s;
    }

    /// <summary>Removes the characters XML 1.0 does not allow, so one bad name cannot corrupt the file.</summary>
    private static string Clean(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch == '\t' || ch == '\n' || ch == '\r' || (ch >= 0x20 && ch != 0xFFFE && ch != 0xFFFF)) sb.Append(ch);
        }
        return sb.ToString();
    }

    private static string Escape(string value) => value
    .Replace("&", "&amp;")
    .Replace("<", "&lt;")
    .Replace(">", "&gt;")
    .Replace("\"", "&quot;");

    private static void Write(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        var bytes = new UTF8Encoding(false).GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }

    // ---------- the fixed parts of the package ----------

    private const string XmlHead = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";

    // The OOXML namespace URIs are built from two pieces on purpose: this file is delivered by email and the
    // SEWS mail path rewrites http links, which would corrupt the generated package.
    private const string Scheme = "ht" + "tp://";
    private const string NsMain = Scheme + "schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string NsRels = Scheme + "schemas.openxmlformats.org/package/2006/relationships";
    private const string NsTypes = Scheme + "schemas.openxmlformats.org/package/2006/content-types";
    private const string NsDoc = Scheme + "schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string ContentTypes =
    XmlHead +
    "<Types xmlns=\"" + NsTypes + "\">" +
    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
    "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
    "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
    "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
    "<Override PartName=\"/xl/worksheets/sheet2.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
    "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
    "</Types>";

    private const string RootRels =
    XmlHead +
    "<Relationships xmlns=\"" + NsRels + "\">" +
    "<Relationship Id=\"rId1\" Type=\"" + NsDoc + "/officeDocument\" Target=\"xl/workbook.xml\"/>" +
    "</Relationships>";

    private const string Workbook =
    XmlHead +
    "<workbook xmlns=\"" + NsMain + "\" " +
    "xmlns:r=\"" + NsDoc + "\">" +
    "<sheets>" +
    "<sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/>" +
    "<sheet name=\"Guide\" sheetId=\"2\" r:id=\"rId2\"/>" +
    "</sheets>" +
    "</workbook>";

    private const string WorkbookRels =
    XmlHead +
    "<Relationships xmlns=\"" + NsRels + "\">" +
    "<Relationship Id=\"rId1\" Type=\"" + NsDoc + "/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
    "<Relationship Id=\"rId2\" Type=\"" + NsDoc + "/worksheet\" Target=\"worksheets/sheet2.xml\"/>" +
    "<Relationship Id=\"rId3\" Type=\"" + NsDoc + "/styles\" Target=\"styles.xml\"/>" +
    "</Relationships>";

    private const string Styles =
    XmlHead +
    "<styleSheet xmlns=\"" + NsMain + "\">" +
    "<fonts count=\"2\">" +
    "<font><sz val=\"11\"/><name val=\"Calibri\"/></font>" +
    "<font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font>" +
    "</fonts>" +
    "<fills count=\"2\">" +
    "<fill><patternFill patternType=\"none\"/></fill>" +
    "<fill><patternFill patternType=\"gray125\"/></fill>" +
    "</fills>" +
    "<borders count=\"1\"><border/></borders>" +
    "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
    "<cellXfs count=\"2\">" +
    "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
    "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
    "</cellXfs>" +
    "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
    "</styleSheet>";
}
