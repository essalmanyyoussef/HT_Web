namespace HT_Web.Services.State; 

// Shift names and hour labels shared by /live and the Production Statistics page. 
public static class ShiftInfo 
{ 
// Default name from the start hour: 04-11 Morning, 12-19 Afternoon, anything else Night. 
public static string DefaultName(int startHour) 
=> startHour >= 4 && startHour < 12 ? "Morning Shift" 
: startHour >= 12 && startHour < 20 ? "Afternoon Shift" 
: "Night Shift"; 

public static string NameOf(string? custom, int startHour) 
=> string.IsNullOrWhiteSpace(custom) ? DefaultName(startHour) : custom.Trim(); 

public static string Hours(int start, int end) => start.ToString("00") + "-" + end.ToString("00"); 
} 
