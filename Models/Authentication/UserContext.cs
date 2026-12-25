namespace HT_Web.Models.Authentication;

public class UserContext
{
    public string DisplayName { get; set; } = string.Empty;
public string Email { get; set; } = string.Empty; 
public string JobTitle { get; set; } = string.Empty; 
public string Department { get; set; } = string.Empty; 
    public List<string> AccessibleSites { get; set; } = new();
    public string SelectedSite { get; set; } = string.Empty;

    public bool IsSuperAdmin { get; set; } = false;
    public bool IsAdmin { get; set; } = false;
    public bool CanViewDashboard { get; set; } = false;
    public bool CanViewProduction { get; set; } = true;
    public bool CanViewStationHistory { get; set; } = true;
    public bool CanViewStationDefects { get; set; } = true;
    public bool CanViewReports { get; set; } = true;
}

public class UserFeaturePermission
{
    public string DisplayName { get; set; } = string.Empty;
    public bool IsAdmin { get; set; } = false;
    public bool CanViewDashboard { get; set; } = false;
    public bool CanViewProduction { get; set; } = true;
    public bool CanViewStationHistory { get; set; } = true;
    public bool CanViewStationDefects { get; set; } = true;
    public bool CanViewReports { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}