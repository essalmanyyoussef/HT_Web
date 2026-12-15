using Dapper;
using HT_Web.Data;
using HT_Web.Models.Live;

namespace HT_Web.Repositories;

// Read-only queries for the live plant dashboard.
// Cheap by construction, measured on the real servers:
// - solvederrors is read by clustered ID range only (never by date: a date scan cost 3.68M reads / 76 s,
// an ID range costs about 4.3k reads / 30-50 ms for 200,000 rows).
// - tests and correlations_trial are read by their (Hostname, DateEnd) indexes, incremental only.
// Every query is NOLOCK + RECOMPILE with a hard timeout.
public sealed class LiveRepository
{
private readonly SqlConnectionFactory _connectionFactory;

public LiveRepository(SqlConnectionFactory connectionFactory)
{
_connectionFactory = connectionFactory;
}

public async Task<DateTime> GetServerNowAsync(string site, CancellationToken ct)
{
const string sql = "SELECT GETDATE()";
using var connection = _connectionFactory.CreateConnection(site);
return await connection.ExecuteScalarAsync<DateTime>(
new CommandDefinition(sql, commandTimeout: 10, cancellationToken: ct));
}

public async Task<long> GetMaxSolvedErrorIdAsync(string site, CancellationToken ct)
{
const string sql = "SELECT COALESCE(MAX(ID), 0) FROM dbo.solvederrors WITH (NOLOCK)";
using var connection = _connectionFactory.CreateConnection(site);
return await connection.ExecuteScalarAsync<long>(
new CommandDefinition(sql, commandTimeout: 15, cancellationToken: ct));
}

public async Task<DateTime?> GetSolvedErrorDateEndAtIdAsync(string site, long id, CancellationToken ct)
{
const string sql = "SELECT DateEnd FROM dbo.solvederrors WITH (NOLOCK) WHERE ID = @id";
using var connection = _connectionFactory.CreateConnection(site);
return await connection.ExecuteScalarAsync<DateTime?>(
new CommandDefinition(sql, new { id }, commandTimeout: 15, cancellationToken: ct));
}

// Some plants may not have the CPV columns: the first time the server says so, that plant is read without them.
 private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> NoCpvSites = new();

 public async Task<List<LiveDefectRow>> GetSolvedErrorsSinceIdAsync(
 string site, long minIdExclusive, DateTime windowStart, CancellationToken ct)
 {
 const string sqlTpl = @"
SELECT ID AS Id, Hostname, Bank, Type, Counterpart1, Counterpart2, Object, {CPV}DateBegin, DateEnd, TimeU
FROM dbo.solvederrors WITH (NOLOCK)
WHERE ID > @minIdExclusive
 AND DateEnd >= @windowStart
ORDER BY ID
OPTION (RECOMPILE);";
 var withCpv = !NoCpvSites.ContainsKey(site);
 using var connection = _connectionFactory.CreateConnection(site);
 try
 {
 var rows = await connection.QueryAsync<LiveDefectRow>(
 new CommandDefinition(sqlTpl.Replace("{CPV}", withCpv ? "CPV1 AS Cpv1, CPV2 AS Cpv2, " : ""), new { minIdExclusive, windowStart }, commandTimeout: 30, cancellationToken: ct));
 return rows.AsList();
 }
 catch (Exception ex) when (withCpv && ex.Message.Contains("Invalid column name", StringComparison.OrdinalIgnoreCase))
 {
 NoCpvSites[site] = true;
 var rows = await connection.QueryAsync<LiveDefectRow>(
 new CommandDefinition(sqlTpl.Replace("{CPV}", ""), new { minIdExclusive, windowStart }, commandTimeout: 30, cancellationToken: ct));
 return rows.AsList();
 }
 }

// Hostnames go into the SQL text as validated varchar literals: an nvarchar parameter against
// these varchar columns would silently turn the index seeks into scans. The regex whitelist
// (machine names only) makes this safe.
private static string HostLiterals(IReadOnlyCollection<string> hostnames)
{
var sb = new System.Text.StringBuilder();
foreach (var h in hostnames)
{
if (!System.Text.RegularExpressions.Regex.IsMatch(h, "^[A-Za-z0-9_\\-]{1,50}$"))
continue;
if (sb.Length > 0)
sb.Append(',');
sb.Append('\'').Append(h).Append('\'');
}
return sb.ToString();
}

public async Task<List<LiveTestRow>> GetTestsSinceAsync(
string site, IReadOnlyCollection<string> hostnames, DateTime since, CancellationToken ct)
{
var hosts = HostLiterals(hostnames);
if (hosts.Length == 0)
return new List<LiveTestRow>();
var sql = @"
SELECT id AS Id, Hostname, Bank, Ref, State, Type, Counterpart1, Object, DateEnd
FROM dbo.tests WITH (NOLOCK)
WHERE Hostname IN (" + hosts + @")
 AND DateEnd > @since
 AND DateEnd <= DATEADD(day, 1, GETDATE())
 AND " + LiveTestRules.NotCheckRefSql(LiveTestRules.For(site), "Ref") + @"
ORDER BY DateEnd
OPTION (RECOMPILE);";
using var connection = _connectionFactory.CreateConnection(site);
var rows = await connection.QueryAsync<LiveTestRow>(
new CommandDefinition(sql, new { since }, commandTimeout: 30, cancellationToken: ct));
return rows.AsList();
}

public async Task<List<LiveBcRow>> GetCorrelationsSinceAsync(
string site, IReadOnlyCollection<string> hostnames, DateTime since, CancellationToken ct)
{
var hosts = HostLiterals(hostnames);
if (hosts.Length == 0)
return new List<LiveBcRow>();
var sql = @"
SELECT ID AS Id, Hostname, BC AS Bc, DateEnd
FROM dbo.correlations_trial WITH (NOLOCK)
WHERE Hostname IN (" + hosts + @")
AND DateEnd > @since
 AND DateEnd <= DATEADD(day, 1, GETDATE())
 AND " + LiveTestRules.ElectricalSql(LiveTestRules.For(site), "Test") + @"
 AND BC IS NOT NULL AND BC <> ''
 AND LEN(BC) > 6
ORDER BY DateEnd
OPTION (RECOMPILE);";
using var connection = _connectionFactory.CreateConnection(site);
var rows = await connection.QueryAsync<LiveBcRow>(
new CommandDefinition(sql, new { since }, commandTimeout: 30, cancellationToken: ct));
return rows.AsList();
}

// Live output of the last two hours, counted from the electrical correlations (one row = one unit).
 // (Hostname, DateEnd) seek on at most two hours of rows. The hourly aggregation catches up later.
 public async Task<List<LiveOutputRow>> GetLiveOutputSinceAsync(
 string site, IReadOnlyCollection<string> hostnames, DateTime since, CancellationToken ct)
 {
 var hosts = HostLiterals(hostnames);
 if (hosts.Length == 0)
 return new List<LiveOutputRow>();
 var sql = @"
SELECT CAST(DateEnd AS date) AS Date, DATEPART(hour, DateEnd) AS Hour, Hostname, COALESCE(Ref, '') AS Ref, COUNT(*) AS Qty
FROM dbo.correlations_trial WITH (NOLOCK)
WHERE Hostname IN (" + hosts + @")
 AND DateEnd >= @since
 AND DateEnd <= DATEADD(day, 1, GETDATE())
 AND " + LiveTestRules.ElectricalSql(LiveTestRules.For(site), "Test") + @"
GROUP BY CAST(DateEnd AS date), DATEPART(hour, DateEnd), Hostname, COALESCE(Ref, '')
OPTION (RECOMPILE);";
 using var connection = _connectionFactory.CreateConnection(site);
 var rows = await connection.QueryAsync<LiveOutputRow>(
 new CommandDefinition(sql, new { since }, commandTimeout: 30, cancellationToken: ct));
 return rows.AsList();
 }

 // Distinct ET banks over a few days: the full list of customers / projects / families of the plant.
 public async Task<List<string>> GetBanksAsync(
 string site, DateTime startDate, DateTime endDate, CancellationToken ct)
 {
 const string sql = @"
SELECT DISTINCT [Bank]
FROM dbo.AggregatedCorrelations WITH (NOLOCK)
WHERE [Date] BETWEEN @StartDate AND @EndDate
 AND [Bank] LIKE '%[_]ET'
 AND [AggregationName] = 'CorrelationsAggregation'
OPTION (RECOMPILE);";
 using var connection = _connectionFactory.CreateConnection(site);
 var rows = await connection.QueryAsync<string>(
 new CommandDefinition(sql, new { StartDate = startDate.Date, EndDate = endDate.Date }, commandTimeout: 60, cancellationToken: ct));
 return rows.Where(b => !string.IsNullOrWhiteSpace(b)).ToList();
 }

 // Hourly output per bank for a longer span (no machine or reference detail): the baseline of the last 3 days comparison.
 public async Task<List<LiveProductionRow>> GetProductionHistoryAsync(
 string site, DateTime startDate, DateTime endDate, CancellationToken ct)
 {
 const string sql = @"
WITH LatestRows AS (
 SELECT
 [Date],
 [Hour],
 [Bank],
 [TotalQty],
 ROW_NUMBER() OVER (
 PARTITION BY [Date], [Hour], [Hostname], [Bank], [Ref]
 ORDER BY [RunTimestamp] DESC
 ) AS rn
 FROM dbo.AggregatedCorrelations WITH (NOLOCK)
 WHERE [Date] BETWEEN @StartDate AND @EndDate
 AND [Bank] LIKE '%[_]ET'
 AND [AggregationName] = 'CorrelationsAggregation'
)
SELECT [Date] AS Date, [Hour] AS Hour, [Bank] AS Bank, SUM([TotalQty]) AS TotalQty
FROM LatestRows
WHERE rn = 1
GROUP BY [Date], [Hour], [Bank]
OPTION (RECOMPILE);";
 using var connection = _connectionFactory.CreateConnection(site);
 var rows = await connection.QueryAsync<LiveProductionRow>(
 new CommandDefinition(sql, new { StartDate = startDate.Date, EndDate = endDate.Date }, commandTimeout: 90, cancellationToken: ct));
 return rows.AsList();
 }

 // Same query the /production page already runs, widened to cover yesterday as well.
public async Task<List<LiveProductionRow>> GetProductionAsync(
string site, DateTime startDate, DateTime endDate, CancellationToken ct)
{
const string sql = @"
WITH LatestRows AS (
SELECT
[Date],
[Hour],
[Hostname],
[Bank],
[Ref],
[TotalQty],
ROW_NUMBER() OVER (
PARTITION BY [Date], [Hour], [Hostname], [Bank], [Ref]
ORDER BY [RunTimestamp] DESC
) AS rn
FROM dbo.AggregatedCorrelations WITH (NOLOCK)
WHERE [Date] BETWEEN @StartDate AND @EndDate
AND [Bank] LIKE '%[_]ET'
AND [AggregationName] = 'CorrelationsAggregation'
)
SELECT [Date] AS Date, [Hour] AS Hour, [Hostname] AS Hostname, [Bank] AS Bank, [Ref] AS Ref, [TotalQty] AS TotalQty
FROM LatestRows
WHERE rn = 1
OPTION (RECOMPILE);";
using var connection = _connectionFactory.CreateConnection(site);
var rows = await connection.QueryAsync<LiveProductionRow>(
new CommandDefinition(sql, new { StartDate = startDate.Date, EndDate = endDate.Date }, commandTimeout: 60, cancellationToken: ct));
return rows.AsList();
}
}

