using MudBlazor;

namespace HT_Web.Components.Shared;

// One palette for the whole app's charts, plus bar charts that show their values.
public static class ChartTheme
{
    public static readonly string[] Palette =
    {
        "#4F46E5", "#06B6D4", "#10B981", "#F59E0B", "#F43F5E",
        "#8B5CF6", "#EC4899", "#14B8A6", "#0EA5E9", "#64748B"
    };

    public static readonly BarChartOptions ValueBars = new() { ShowValues = true, ChartPalette = Palette };
}
