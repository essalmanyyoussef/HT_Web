using System.Text.Json;
using HT_Web.Models.Authentication;
using Microsoft.AspNetCore.Hosting;

namespace HT_Web.Services.Authentication;

public class AppPermissionsService
{
    private static readonly HashSet<string> SuperAdmins = new(StringComparer.OrdinalIgnoreCase)
    {
        "Essalmany, Youssef (Kenitra)",
        "essalmy"
    };

    private readonly string _filePath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public AppPermissionsService(IWebHostEnvironment env)
    {
        var dir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "user-permissions.json");
    }

    public bool IsSuperAdmin(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return false;

        return SuperAdmins.Contains(displayName.Trim());
    }

    public async Task<List<UserFeaturePermission>> GetAllAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return await ReadUnsafeAsync();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ApplyPermissionsAsync(UserContext user)
    {
        if (IsSuperAdmin(user.DisplayName))
        {
            user.IsSuperAdmin = true;
            user.IsAdmin = true;
            user.CanViewDashboard = true;
            user.CanViewProduction = true;
            user.CanViewStationHistory = true;
            user.CanViewStationDefects = true;
            user.CanViewReports = true;
            return;
        }

        var rules = await GetAllAsync();
        var rule = rules.FirstOrDefault(r =>
            string.Equals(r.DisplayName.Trim(), user.DisplayName.Trim(), StringComparison.OrdinalIgnoreCase));

        if (rule is not null)
        {
            user.IsSuperAdmin = false;
            user.IsAdmin = rule.IsAdmin;
            user.CanViewDashboard = rule.CanViewDashboard;
            user.CanViewProduction = rule.CanViewProduction;
            user.CanViewStationHistory = rule.CanViewStationHistory;
            user.CanViewStationDefects = rule.CanViewStationDefects;
            user.CanViewReports = rule.CanViewReports;
        }
        else
        {
            // Safe defaults for regular authorized SEWS users (Admin & Dashboard restricted by default)
            user.IsSuperAdmin = false;
            user.IsAdmin = false;
            user.CanViewDashboard = false;
            user.CanViewProduction = true;
            user.CanViewStationHistory = true;
            user.CanViewStationDefects = true;
            user.CanViewReports = true;
        }
    }

    public async Task SaveRuleAsync(UserFeaturePermission rule)
    {
        if (string.IsNullOrWhiteSpace(rule.DisplayName))
            return;

        await _lock.WaitAsync();
        try
        {
            var list = await ReadUnsafeAsync();
            var existing = list.FirstOrDefault(r =>
                string.Equals(r.DisplayName.Trim(), rule.DisplayName.Trim(), StringComparison.OrdinalIgnoreCase));

            rule.DisplayName = rule.DisplayName.Trim();
            rule.UpdatedAt = DateTime.Now;

            if (existing is not null)
            {
                existing.IsAdmin = rule.IsAdmin;
                existing.CanViewDashboard = rule.CanViewDashboard;
                existing.CanViewProduction = rule.CanViewProduction;
                existing.CanViewStationHistory = rule.CanViewStationHistory;
                existing.CanViewStationDefects = rule.CanViewStationDefects;
                existing.CanViewReports = rule.CanViewReports;
                existing.UpdatedAt = rule.UpdatedAt;
            }
            else
            {
                list.Add(rule);
            }

            await WriteUnsafeAsync(list);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task DeleteRuleAsync(string displayName)
    {
        await _lock.WaitAsync();
        try
        {
            var list = await ReadUnsafeAsync();
            list.RemoveAll(r => string.Equals(r.DisplayName.Trim(), displayName.Trim(), StringComparison.OrdinalIgnoreCase));
            await WriteUnsafeAsync(list);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<List<UserFeaturePermission>> ReadUnsafeAsync()
    {
        var main = await TryReadFileAsync(_filePath);
        if (main is not null)
            return main;
        // Main file missing or corrupt: fall back to the last good copy kept by File.Replace.
        var backup = await TryReadFileAsync(_filePath + ".bak");
        return backup ?? new List<UserFeaturePermission>();
    }

    private static async Task<List<UserFeaturePermission>?> TryReadFileAsync(string path)
    {
        if (!File.Exists(path))
            return null;
        try
        {
            var json = await File.ReadAllTextAsync(path);
            return JsonSerializer.Deserialize<List<UserFeaturePermission>>(json)
                ?? new List<UserFeaturePermission>();
        }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
    }

    private async Task WriteUnsafeAsync(List<UserFeaturePermission> list)
    {
        // Atomic write: temp file, then swap. A crash mid-write leaves no half-written file.
        var opts = new JsonSerializerOptions { WriteIndented = true };
        var json = JsonSerializer.Serialize(list.OrderBy(x => x.DisplayName).ToList(), opts);
        var tempPath = _filePath + ".tmp";
        await File.WriteAllTextAsync(tempPath, json);
        if (File.Exists(_filePath))
            File.Replace(tempPath, _filePath, _filePath + ".bak", ignoreMetadataErrors: true);
        else
            File.Move(tempPath, _filePath);
    }
}