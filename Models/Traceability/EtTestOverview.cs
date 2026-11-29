namespace HT_Web.Models.Traceability;

public class EtTestOverview
{
    public DateTime DateBegin { get; set; }
    public DateTime DateEnd { get; set; }
    public int State { get; set; }
    public string Hostname { get; set; } = string.Empty;
    public string? Bank { get; set; }
    public string ProcessName { get; set; } = "Electrical Test";
    public int TotalEtTestsCount { get; set; } = 1;

    public bool IsOk => State == 0;
    public TimeSpan Duration => DateEnd >= DateBegin ? DateEnd - DateBegin : TimeSpan.Zero;
}