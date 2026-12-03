using System.DirectoryServices.AccountManagement;
using System.Security.Principal;
using Dapper;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.SqlClient;

namespace ET_Training.Data;

public static class Roles
{
    public const string None = "None";
    public const string SuperAdmin = "SuperAdmin";
    public const string Admin = "Admin";
    public const string Trainer = "Trainer";
    public const string User = "User";
    public static readonly string[] All = { SuperAdmin, Admin, Trainer, User };
}

public class AccessEntry
{
    public int Id_access { get; set; }
    public string DisplayName { get; set; } = "";
    public string Role { get; set; } = Roles.User;
    public int? Id_site { get; set; }
    public int? ID_employe { get; set; }
    public bool IsActive { get; set; } = true;
    public string? SiteName { get; set; }
    public string? EmployeeName { get; set; }
}

/// <summary>Who is connected (AD display name) and what he can do. Scoped: one per user circuit.</summary>
public class AccessService
{
    private readonly string _cs;
    private readonly AuthenticationStateProvider _auth;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _names = new();
    private string _displayName = "";
    /// <summary>DOMAIN\user of the VISITOR (from Windows/Negotiate authentication), empty if not authenticated.</summary>
    public string Login { get; private set; } = "";
    private bool _loaded;

    public AccessService(IConfiguration config, AuthenticationStateProvider auth)
    {
        _auth = auth;
        _cs = config.GetConnectionString("TrainingDb")
        ?? throw new InvalidOperationException("ConnectionStrings:TrainingDb is missing in appsettings.json");
    }

    public string DisplayName => _displayName;
    public string Role { get; private set; } = Roles.None;
    public int? SiteId { get; private set; }
    public int? EmployeeId { get; private set; }
    /// <summary>No active SuperAdmin in the table yet (or table missing): the connected user acts as Super admin.</summary>
    public bool Bootstrap { get; private set; }
    public bool TableMissing { get; private set; }

    public bool IsSuper => Role == Roles.SuperAdmin;
    public bool HasAccess => Role != Roles.None;
    public bool CanSeeSetup => Role is Roles.SuperAdmin or Roles.Admin or Roles.Trainer;

    public bool CanRead(int? siteId, int? employeeId) => Role switch
    {
        Roles.SuperAdmin => true,
        Roles.Admin or Roles.Trainer => siteId != null && siteId == SiteId,
        Roles.User => employeeId != null && employeeId == EmployeeId,
        _ => false
    };

    public bool CanWriteSite(int? siteId) => Role switch
    {
        Roles.SuperAdmin => true,
        Roles.Admin => siteId != null && siteId == SiteId,
        _ => false
    };

    public bool PathAllowed(string path)
    {
        var p = (path ?? "").Trim('/').ToLowerInvariant();
        var first = p.Split('/', '?', '#')[0];
        if (!HasAccess) return false;
        return first switch
        {
            "administration" => IsSuper,
            "sites" or "functions" or "categories" or "courses" => CanSeeSetup,
            _ => true
        };
    }

    public async Task EnsureLoaded()
    {
        if (!_loaded) await Reload();
    }

    public async Task Reload()
    {
        await ResolveIdentity();
        Role = Roles.None; SiteId = null; EmployeeId = null; Bootstrap = false; TableMissing = false;
        try
        {
            using var c = new SqlConnection(_cs);
            var rows = (await c.QueryAsync<AccessEntry>(
            "SELECT Id_access, DisplayName, [Role] AS Role, Id_site, ID_employe, IsActive FROM dbo.tbl_access WHERE IsActive = 1")).ToList();
            if (!rows.Any(r => r.Role == Roles.SuperAdmin))
            {
                Bootstrap = true;
                Role = Roles.SuperAdmin;
            }
            else
            {
                var me = rows.FirstOrDefault(r => string.Equals(r.DisplayName.Trim(), DisplayName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (me != null)
                {
                    Role = me.Role;
                    SiteId = me.Id_site;
                    EmployeeId = me.ID_employe;
                    if (Role == Roles.User && EmployeeId != null)
                        SiteId = await c.ExecuteScalarAsync<int?>("SELECT Id_site FROM dbo.tbl_employe WHERE ID_employe=@id", new { id = EmployeeId });
                }
            }
        }
        catch (SqlException ex) when (ex.Number == 208)
        {
            TableMissing = true;
            Bootstrap = true;
            Role = Roles.SuperAdmin;
        }
        _loaded = true;
    }

    // ---------- Administration (Super admin only) ----------
    private void RequireSuper()
    {
        if (!IsSuper) throw new UnauthorizedAccessException("Only a Super admin can manage access.");
    }

    public async Task<List<AccessEntry>> GetAll()
    {
        await EnsureLoaded();
        RequireSuper();
        using var c = new SqlConnection(_cs);
        return (await c.QueryAsync<AccessEntry>(
        @"SELECT a.Id_access, a.DisplayName, a.[Role] AS Role, a.Id_site, a.ID_employe, a.IsActive,
s.SiteName, e.[Name] AS EmployeeName
FROM dbo.tbl_access a
LEFT JOIN dbo.tbl_Site s ON s.Id_site = a.Id_site
LEFT JOIN dbo.tbl_employe e ON e.ID_employe = a.ID_employe
ORDER BY a.[Role], a.DisplayName")).ToList();
    }

    public async Task Save(AccessEntry x)
    {
        await EnsureLoaded();
        RequireSuper();
        x.DisplayName = (x.DisplayName ?? "").Trim();
        if (x.DisplayName.Length == 0) throw new InvalidOperationException("Display name is required.");
        if (!Roles.All.Contains(x.Role)) throw new InvalidOperationException("Choose a role.");
        if ((x.Role == Roles.Admin || x.Role == Roles.Trainer) && x.Id_site == null)
            throw new InvalidOperationException("Choose a site for this role.");
        if (x.Role == Roles.User && x.ID_employe == null)
            throw new InvalidOperationException("Choose the employee for this user.");
        if (x.Role == Roles.SuperAdmin) { x.Id_site = null; x.ID_employe = null; }
        if (x.Role == Roles.Admin || x.Role == Roles.Trainer) x.ID_employe = null;
        if (x.Role == Roles.User) x.Id_site = null;
        using var c = new SqlConnection(_cs);
        if (x.Id_access == 0)
            await c.ExecuteAsync(
            @"INSERT INTO dbo.tbl_access (DisplayName, [Role], Id_site, ID_employe, IsActive)
VALUES (@DisplayName, @Role, @Id_site, @ID_employe, @IsActive)", x);
        else
            await c.ExecuteAsync(
            @"UPDATE dbo.tbl_access SET DisplayName=@DisplayName, [Role]=@Role, Id_site=@Id_site,
ID_employe=@ID_employe, IsActive=@IsActive WHERE Id_access=@Id_access", x);
        await Reload();
    }

    public async Task Delete(int id)
    {
        await EnsureLoaded();
        RequireSuper();
        using var c = new SqlConnection(_cs);
        await c.ExecuteAsync("DELETE FROM dbo.tbl_access WHERE Id_access=@id", new { id });
        await Reload();
    }

    private async Task ResolveIdentity()
    {
        Login = ""; _displayName = "";
        try
        {
            var state = await _auth.GetAuthenticationStateAsync();
            var id = state.User.Identity;
            if (id != null && id.IsAuthenticated && !string.IsNullOrWhiteSpace(id.Name))
            {
                Login = id.Name!;
                _displayName = _names.GetOrAdd(Login, ResolveDisplayName);
            }
        }
        catch { }
    }

    // Cross-domain: the visitor can be SEWS\user (NTLM) or user@sews.domain (Kerberos) while the
    // app runs in the TDD domain. Look the display name up in the VISITOR'S domain first, then in
    // the app's own domain. If no domain trust exists the lookup fails and the raw login is kept;
    // in that case put "SEWS\user" as DisplayName in tbl_access and the match still works.
    private static string ResolveDisplayName(string login)
    {
        var sam = login;
        string? dom = null;
        var bs = login.LastIndexOf('\\');
        var at = login.IndexOf('@');
        if (bs >= 0) { dom = login[..bs]; sam = login[(bs + 1)..]; }
        else if (at >= 0) { sam = login[..at]; dom = login[(at + 1)..]; }

        var domains = dom != null ? new[] { dom, null } : new string?[] { null };
        foreach (var d in domains)
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    using var ctx = d == null
                    ? new PrincipalContext(ContextType.Domain)
                    : new PrincipalContext(ContextType.Domain, d);
                    using var u = UserPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, sam);
                    if (!string.IsNullOrWhiteSpace(u?.DisplayName)) return u!.DisplayName!;
                }
            }
            catch { }
        }
        return login;
    }
}
