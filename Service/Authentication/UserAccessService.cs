using System.DirectoryServices.AccountManagement; 
using System.DirectoryServices; 
using Microsoft.AspNetCore.Components.Authorization; 
using System.Runtime.Versioning;
using System.Security.Principal;
using HT_Web.Models.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HT_Web.Services.Authentication;

public class UserAccessService : IUserAccessService
{
    private readonly AuthenticationApiService _authApi;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;
private readonly ILogger<UserAccessService> _logger; 
private readonly IServiceProvider _services; 

    public UserAccessService(
        AuthenticationApiService authApi,
        IHttpContextAccessor httpContextAccessor,
        IWebHostEnvironment env,
        IConfiguration config,
ILogger<UserAccessService> logger, 
IServiceProvider services) 
    {
        _authApi = authApi;
        _httpContextAccessor = httpContextAccessor;
        _env = env;
        _config = config;
_logger = logger; 
_services = services; 
    }

    public async Task<UserContext?> GetCurrentUserAsync()
    {
var identityName = await ResolveIdentityNameAsync(); 
var (candidates, displayName, email) = ResolveCurrentUser(identityName); 

string jobTitle = string.Empty; 
string department = string.Empty; 
if (OperatingSystem.IsWindows()) 
{ 
var (extraDomain, extraSam) = SplitDomainAndUser(identityName); 
extraDomain ??= Environment.UserDomainName; 
extraSam ??= Environment.UserName; 
(jobTitle, department) = ResolveAdExtras(extraDomain, extraSam); 
} 

        AuthenticationResponse authResponse = new();
        string matchedName = displayName;

        foreach (var candidate in candidates)
        {
            authResponse = await _authApi.GetSitesAsync(candidate);
            if (authResponse.HasAccess)
            {
                matchedName = candidate;
                break;
            }
        }

        return new UserContext
        {
            DisplayName = matchedName,
Email = email, 
JobTitle = jobTitle, 
Department = department, 
            AccessibleSites = authResponse.AccessibleSites,
            SelectedSite = authResponse.AccessibleSites.FirstOrDefault() ?? string.Empty,
            IsAdmin = authResponse.HasAccess
        };
    }

private (List<string> Candidates, string DisplayName, string Email) ResolveCurrentUser(string? identityName) 
    {
var (domain, samName) = SplitDomainAndUser(identityName); 
        domain ??= Environment.UserDomainName;
        samName ??= Environment.UserName;

        if (OperatingSystem.IsWindows())
        {
            var adResult = ResolveFromActiveDirectory(domain, samName);
            if (adResult.Candidates.Count > 1 || !string.Equals(adResult.DisplayName, samName, StringComparison.OrdinalIgnoreCase))
            {
                return adResult;
            }
        }

        var fallbackCandidates = new List<string> { samName };
        var fallbackDisplay = samName;

        if (_env.IsDevelopment())
        {
            var devUser = _config["Authentication:DevFallbackFullName"];
            if (!string.IsNullOrWhiteSpace(devUser))
            {
                fallbackCandidates.Insert(0, devUser.Trim());
                fallbackDisplay = devUser.Trim();
            }
        }

 return (fallbackCandidates, fallbackDisplay, string.Empty);
    }

    [SupportedOSPlatform("windows")]
private static string? GetWindowsIdentityName() => WindowsIdentity.GetCurrent()?.Name; 

// Order matters: the signed-in user first (works when the app is hosted behind Windows 
// authentication), then the HTTP identity, then the Windows account the app runs as. 
private async Task<string?> ResolveIdentityNameAsync() 
{ 
try 
{ 
var provider = _services.GetService(typeof(AuthenticationStateProvider)) as AuthenticationStateProvider; 
if (provider != null) 
{ 
var state = await provider.GetAuthenticationStateAsync(); 
var name = state.User.Identity?.Name; 
if (!string.IsNullOrWhiteSpace(name)) return name; 
} 
} 
catch { } 

var httpName = _httpContextAccessor.HttpContext?.User?.Identity?.Name; 
if (!string.IsNullOrWhiteSpace(httpName)) return httpName; 

if (OperatingSystem.IsWindows()) return GetWindowsIdentityName(); 
return null; 
} 

    [SupportedOSPlatform("windows")]
    private (List<string> Candidates, string DisplayName, string Email) ResolveFromActiveDirectory(string domain, string samName)
    {
        var candidates = new List<string>();
        string displayName = samName;
 string email = string.Empty;
        string? adError = null;

        try
        {
            UserPrincipal? principal = null;

            // 1. Try explicit domain PrincipalContext lookup
            try
            {
                using var domainContext = !string.IsNullOrWhiteSpace(domain)
                    ? new PrincipalContext(ContextType.Domain, domain)
                    : new PrincipalContext(ContextType.Domain);

                principal = UserPrincipal.FindByIdentity(domainContext, IdentityType.SamAccountName, samName);
            }
            catch (Exception ex)
            {
                adError = $"PC({domain}): {ex.Message}";
                _logger.LogWarning(ex, "PrincipalContext lookup failed for {Domain}\\{SamName}", domain, samName);
            }

            // 2. Fallback to UserPrincipal.Current
            if (principal == null || string.IsNullOrWhiteSpace(principal.DisplayName))
            {
                try
                {
                    principal = UserPrincipal.Current;
                }
                catch (Exception ex)
                {
                    adError = $"{adError} | Current: {ex.Message}";
                    _logger.LogWarning(ex, "UserPrincipal.Current failed for {SamName}", samName);
                }
            }

            if (principal != null)
            {
                if (!string.IsNullOrWhiteSpace(principal.DisplayName))
                {
                    candidates.Add(principal.DisplayName.Trim());
                    displayName = principal.DisplayName.Trim();
                }

                if (!string.IsNullOrWhiteSpace(principal.Name) && !candidates.Contains(principal.Name.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    candidates.Add(principal.Name.Trim());
                }

                var fullName = $"{principal.GivenName} {principal.Surname}".Trim();
                if (!string.IsNullOrWhiteSpace(fullName) && !candidates.Contains(fullName, StringComparer.OrdinalIgnoreCase))
                {
                    candidates.Add(fullName);
                }

 email = ReadAdEmail(principal);
            }
        }
        catch (Exception ex)
        {
            adError = $"{adError} | AD: {ex.Message}";
        }

        if (candidates.Count == 0 && !string.IsNullOrWhiteSpace(adError))
        {
            displayName = $"{samName} [{adError}]";
        }

        if (!candidates.Contains(samName, StringComparer.OrdinalIgnoreCase))
        {
            candidates.Add(samName);
        }

        return (candidates, displayName, email);
    }

[SupportedOSPlatform("windows")] 
private static string ReadAdEmail(UserPrincipal principal) 
{ 
try 
{ 
if (principal.GetUnderlyingObject() is DirectoryEntry entry) 
{ 
entry.RefreshCache(new[] { "proxyAddresses", "mail", "userPrincipalName" }); 

var primary = string.Empty; 
foreach (var value in entry.Properties["proxyAddresses"]) 
{ 
var text = value as string; 
if (text != null && text.StartsWith("SMTP:", StringComparison.Ordinal)) 
{ 
primary = text.Substring(5).Trim(); 
} 
} 
if (!string.IsNullOrWhiteSpace(primary)) return primary; 

var mail = (entry.Properties["mail"].Value as string)?.Trim(); 
if (!string.IsNullOrWhiteSpace(mail)) return mail; 

var upn = (entry.Properties["userPrincipalName"].Value as string)?.Trim(); 
if (!string.IsNullOrWhiteSpace(upn)) return upn; 
} 
} 
catch { } 

if (!string.IsNullOrWhiteSpace(principal.EmailAddress)) return principal.EmailAddress.Trim(); 
if (!string.IsNullOrWhiteSpace(principal.UserPrincipalName)) return principal.UserPrincipalName.Trim(); 
return string.Empty; 
} 

[SupportedOSPlatform("windows")] 
private (string JobTitle, string Department) ResolveAdExtras(string? domain, string? samName) 
{ 
var jobTitle = string.Empty; 
var department = string.Empty; 
try 
{ 
using var domainContext = !string.IsNullOrWhiteSpace(domain) 
? new PrincipalContext(ContextType.Domain, domain) 
: new PrincipalContext(ContextType.Domain); 
using var principal = UserPrincipal.FindByIdentity(domainContext, IdentityType.SamAccountName, samName); 
if (principal != null && principal.GetUnderlyingObject() is DirectoryEntry entry) 
{ 
entry.RefreshCache(new[] { "title", "department" }); 
jobTitle = (entry.Properties["title"].Value as string)?.Trim() ?? string.Empty; 
department = (entry.Properties["department"].Value as string)?.Trim() ?? string.Empty; 
} 
} 
catch (Exception ex) 
{ 
_logger.LogWarning(ex, "AD job title lookup failed for {SamName} in {Domain}", domain, samName); 
} 
return (jobTitle, department); 
} 

 private static (string? Domain, string? User) SplitDomainAndUser(string? accountName)
    {
        if (string.IsNullOrWhiteSpace(accountName))
            return (null, null);

        var idx = accountName.IndexOf('\\');
        if (idx > 0 && idx < accountName.Length - 1)
        {
            return (accountName[..idx], accountName[(idx + 1)..]);
        }

        return (null, accountName);
    }
}
