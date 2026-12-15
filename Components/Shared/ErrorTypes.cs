namespace HT_Web.Components.Shared;

// One source of truth for error type names and colors, keyed by the DB "Type" code.
// Same code = same name and same color everywhere (chips, filters, charts, PDF).
public static class ErrorTypes
{
    public static string Name(int code) => code switch
    {
        0 => "Missing Detection",
        1 => "Extra Detection",
        2 => "Missing Connector",
        3 => "Extra Connector",
        4 => "Short Through Diode",
        5 => "Open In Diode",
        6 => "Diode Inverted",
        7 => "Inversion",
        8 => "Possible Inversion",
        9 => "Short-circuit",
        10 => "No Continuity",
        11 => "Bad End",
        _ => $"Type {code}"
    };

    // Colors follow severity (most critical first, hot to calm):
    // 9 Short-circuit, 4 Short Through Diode, 7 Inversion, 6 Diode Inverted, 11 Bad End,
    // 8 Possible Inversion, 2 Missing Connector, 5 Open In Diode, 10 No Continuity,
    // 3 Extra Connector, 0 Missing Detection, 1 Extra Detection.
    // Red is reserved for the most critical type (severity order, not arbitrary).
    public static string Hex(int code) => code switch
    {
        9 => "#DC2626",
        4 => "#EA580C",
        7 => "#F97316",
        6 => "#F59E0B",
        11 => "#EAB308",
        8 => "#84CC16",
        2 => "#14B8A6",
        5 => "#06B6D4",
        10 => "#3B82F6",
        3 => "#6366F1",
        0 => "#8B5CF6",
        1 => "#94A3B8",
        _ => "#64748B"
    };

    public static bool IsLight(string hex)
    {
        if (hex.Length < 7 || hex[0] != '#') return false;
        int r = Convert.ToInt32(hex.Substring(1, 2), 16);
        int g = Convert.ToInt32(hex.Substring(3, 2), 16);
        int b = Convert.ToInt32(hex.Substring(5, 2), 16);
        return (0.299 * r + 0.587 * g + 0.114 * b) > 160;
    }

    public static string ChipStyle(int code)
    {
        var hex = Hex(code);
        var fg = IsLight(hex) ? "#1F2937" : "#FFFFFF";
        return $"background: {hex}; color: {fg};";
    }
}