using Dapper;
using ET_Training.Models;
using Microsoft.Data.SqlClient;

namespace ET_Training.Data;

public class TrainingRepository
{
    private readonly string _cs;
    private readonly AccessService _acc;

    public TrainingRepository(IConfiguration config, AccessService acc)
    {
        _acc = acc;
        _cs = config.GetConnectionString("TrainingDb")
        ?? throw new InvalidOperationException("ConnectionStrings:TrainingDb is missing in appsettings.json");
    }

    private SqlConnection Open() => new SqlConnection(_cs);

    private async Task RequireSuper(string what)
    {
        await _acc.EnsureLoaded();
        if (!_acc.IsSuper) throw new UnauthorizedAccessException($"Read only: only a Super admin can change {what}.");
    }

    private async Task<int?> SiteOf(int employeeId)
    {
        using var c = Open();
        return await c.ExecuteScalarAsync<int?>("SELECT Id_site FROM dbo.tbl_employe WHERE ID_employe=@employeeId", new { employeeId });
    }

    private async Task RequireWriteEmployee(int employeeId)
    {
        await _acc.EnsureLoaded();
        var site = await SiteOf(employeeId);
        if (!_acc.CanWriteSite(site)) throw new UnauthorizedAccessException("Read only: you cannot change data of this employee/site.");
    }

    // ---------- Sites ----------
    public async Task<List<Site>> GetSites()
    {
        await _acc.EnsureLoaded();
        if (!_acc.HasAccess) return new();
        using var c = Open();
        var all = (await c.QueryAsync<Site>("SELECT Id_site, SiteName, Country FROM dbo.tbl_Site ORDER BY SiteName")).ToList();
        return _acc.IsSuper ? all : all.Where(x => x.Id_site == _acc.SiteId).ToList();
    }
    public async Task SaveSite(Site x)
    {
        await RequireSuper("sites");
        using var c = Open();
        if (x.Id_site == 0)
            await c.ExecuteAsync("INSERT INTO dbo.tbl_Site (SiteName, Country) VALUES (@SiteName, @Country)", x);
        else
            await c.ExecuteAsync("UPDATE dbo.tbl_Site SET SiteName=@SiteName, Country=@Country WHERE Id_site=@Id_site", x);
    }
    public async Task DeleteSite(int id)
    {
        await RequireSuper("sites");
        using var c = Open();
        await c.ExecuteAsync("DELETE FROM dbo.tbl_Site WHERE Id_site=@id", new { id });
    }

    // ---------- Functions ----------
    public async Task<List<FunctionItem>> GetFunctions()
    {
        await _acc.EnsureLoaded();
        if (!_acc.HasAccess) return new();
        using var c = Open();
        return (await c.QueryAsync<FunctionItem>("SELECT Id_Function, FunctionName FROM dbo.tbl_function ORDER BY FunctionName")).ToList();
    }
    public async Task SaveFunction(FunctionItem x)
    {
        await RequireSuper("functions");
        using var c = Open();
        if (x.Id_Function == 0)
            await c.ExecuteAsync("INSERT INTO dbo.tbl_function (FunctionName) VALUES (@FunctionName)", x);
        else
            await c.ExecuteAsync("UPDATE dbo.tbl_function SET FunctionName=@FunctionName WHERE Id_Function=@Id_Function", x);
    }
    public async Task DeleteFunction(int id)
    {
        await RequireSuper("functions");
        using var c = Open();
        await c.ExecuteAsync("DELETE FROM dbo.tbl_function WHERE Id_Function=@id", new { id });
    }

    // ---------- Categories ----------
    public async Task<List<Category>> GetCategories()
    {
        await _acc.EnsureLoaded();
        if (!_acc.HasAccess) return new();
        using var c = Open();
        return (await c.QueryAsync<Category>("SELECT Id_Category, CategoryName FROM dbo.tbl_category ORDER BY CategoryName")).ToList();
    }
    public async Task SaveCategory(Category x)
    {
        await RequireSuper("categories");
        using var c = Open();
        if (x.Id_Category == 0)
            await c.ExecuteAsync("INSERT INTO dbo.tbl_category (CategoryName) VALUES (@CategoryName)", x);
        else
            await c.ExecuteAsync("UPDATE dbo.tbl_category SET CategoryName=@CategoryName WHERE Id_Category=@Id_Category", x);
    }
    public async Task DeleteCategory(int id)
    {
        await RequireSuper("categories");
        using var c = Open();
        await c.ExecuteAsync("DELETE FROM dbo.tbl_category WHERE Id_Category=@id", new { id });
    }

    // ---------- Courses ----------
    public async Task<List<Course>> GetCourses()
    {
        await _acc.EnsureLoaded();
        if (!_acc.HasAccess) return new();
        using var c = Open();
        return (await c.QueryAsync<Course>(
        @"SELECT co.ID_Course, co.CourseName, co.Id_Category, ca.CategoryName
FROM dbo.tbl_courses co
JOIN dbo.tbl_category ca ON ca.Id_Category = co.Id_Category
ORDER BY co.CourseName")).ToList();
    }
    public async Task SaveCourse(Course x)
    {
        await RequireSuper("courses");
        using var c = Open();
        if (x.ID_Course == 0)
            await c.ExecuteAsync("INSERT INTO dbo.tbl_courses (CourseName, Id_Category) VALUES (@CourseName, @Id_Category)", x);
        else
            await c.ExecuteAsync("UPDATE dbo.tbl_courses SET CourseName=@CourseName, Id_Category=@Id_Category WHERE ID_Course=@ID_Course", x);
    }
    public async Task DeleteCourse(int id)
    {
        await RequireSuper("courses");
        using var c = Open();
        await c.ExecuteAsync("DELETE FROM dbo.tbl_courses WHERE ID_Course=@id", new { id });
    }

    // ---------- Employees ----------
    public async Task<List<Employee>> GetEmployees()
    {
        await _acc.EnsureLoaded();
        if (!_acc.HasAccess) return new();
        using var c = Open();
        var list = (await c.QueryAsync<Employee>(
        @"SELECT e.ID_employe, e.[Name], e.Id_site, e.EmailAddress, e.Username, e.Id_Function,
e.Date_emp, e.Date_Leave, e.IsActive, s.SiteName, f.FunctionName
FROM dbo.tbl_employe e
JOIN dbo.tbl_Site s ON s.Id_site = e.Id_site
JOIN dbo.tbl_function f ON f.Id_Function = e.Id_Function
ORDER BY e.[Name]")).ToList();
        return _acc.IsSuper ? list : list.Where(e => _acc.CanRead(e.Id_site, e.ID_employe)).ToList();
    }
    public async Task SaveEmployee(Employee x)
    {
        await _acc.EnsureLoaded();
        if (!_acc.CanWriteSite(x.Id_site)) throw new UnauthorizedAccessException("Read only: you cannot change employees of this site.");
        if (x.ID_employe != 0) await RequireWriteEmployee(x.ID_employe);
        using var c = Open();
        if (x.ID_employe == 0)
            await c.ExecuteAsync(
            @"INSERT INTO dbo.tbl_employe ([Name], Id_site, EmailAddress, Username, Id_Function, Date_emp, Date_Leave, IsActive)
VALUES (@Name, @Id_site, @EmailAddress, @Username, @Id_Function, @Date_emp, @Date_Leave, @IsActive)", x);
        else
            await c.ExecuteAsync(
            @"UPDATE dbo.tbl_employe SET [Name]=@Name, Id_site=@Id_site, EmailAddress=@EmailAddress, Username=@Username,
Id_Function=@Id_Function, Date_emp=@Date_emp, Date_Leave=@Date_Leave, IsActive=@IsActive
WHERE ID_employe=@ID_employe", x);
    }
    public async Task DeleteEmployee(int id)
    {
        await RequireWriteEmployee(id);
        using var c = Open();
        await c.ExecuteAsync("DELETE FROM dbo.tbl_employe WHERE ID_employe=@id", new { id });
    }

    // ---------- Course assignments ----------
    public async Task<HashSet<int>> GetAssignedCourseIds(int employeeId)
    {
        await _acc.EnsureLoaded();
        if (!_acc.CanRead(await SiteOf(employeeId), employeeId)) return new HashSet<int>();
        using var c = Open();
        var rows = await c.QueryAsync<int>("SELECT ID_Course FROM dbo.tbl_employe_course WHERE ID_employe=@employeeId", new { employeeId });
        return rows.ToHashSet();
    }
    public async Task SaveEmployeeCourses(int employeeId, IReadOnlyCollection<int> courseIds)
    {
        await RequireWriteEmployee(employeeId);
        using var c = Open();
        c.Open();
        using var tx = c.BeginTransaction();
        await c.ExecuteAsync("DELETE FROM dbo.tbl_employe_course WHERE ID_employe=@employeeId", new { employeeId }, tx);
        foreach (var id in courseIds)
            await c.ExecuteAsync("INSERT INTO dbo.tbl_employe_course (ID_employe, ID_Course) VALUES (@employeeId, @id)", new { employeeId, id }, tx);
        tx.Commit();
    }

    // ---------- Dashboard ----------
    /// <summary>All course-assignment links the visitor may see (used by the dashboard charts).</summary>
    public async Task<List<EmployeeCourseLink>> GetCourseLinks()
    {
        await _acc.EnsureLoaded();
        if (!_acc.HasAccess) return new();
        using var c = Open();
        var rows = (await c.QueryAsync<EmployeeCourseLink>(
        @"SELECT ec.ID_employe, ec.ID_Course, e.Id_site
FROM dbo.tbl_employe_course ec
JOIN dbo.tbl_employe e ON e.ID_employe = ec.ID_employe")).ToList();
        return _acc.IsSuper ? rows : rows.Where(r => _acc.CanRead(r.Id_site, r.ID_employe)).ToList();
    }

    /// <summary>Turns SQL errors into a short readable message.</summary>
    public static string Explain(Exception ex)
    {
        if (ex is SqlException s)
        {
            return s.Number switch
            {
                2601 or 2627 => "Already exists (duplicate value).",
                547 => "Cannot do this: the row is linked to other data (foreign key) or a date check failed.",
                515 => "A required field is empty.",
                _ => "SQL error: " + s.Message
            };
        }
        return ex.Message;
    }
}

/// <summary>One row of dbo.tbl_employe_course with the employee's site, for the dashboard.</summary>
public class EmployeeCourseLink
{
    public int ID_employe { get; set; }
    public int ID_Course { get; set; }
    public int? Id_site { get; set; }
}
