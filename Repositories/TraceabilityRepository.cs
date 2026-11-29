using System.Data;
using Dapper;
using HT_Web.Data;
using HT_Web.Models.Traceability;

namespace HT_Web.Repositories;

public class TraceabilityRepository : ITraceabilityRepository
{
    private readonly SqlConnectionFactory _connectionFactory;

    private static DbString Ansi(string value) => new() { Value = value, IsAnsi = true, Length = Math.Max(value.Length, 255) };

    public TraceabilityRepository(
        SqlConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<List<TraceabilityRecord>>
        GetTraceabilityByFinalLabelAsync(
            string site,
            string finalLabel)
    {
        using var connection =
            _connectionFactory.CreateConnection(site);

        await connection.OpenAsync();

        const string sql =
"""
SELECT DISTINCT
    Ref             AS Reference,
    BC              AS TravelTicketLabel,
    Test            AS Station,
    IN_Barcode_1    AS SecondLabel,
    IN_Barcode_2    AS ThirdTravelTicketLabel,
    IN_Barcode_3    AS FourthTravelTicketLabel,
    OUT_Barcode     AS FinalLabel,
    DateEnd         AS TestDate,
    Rework          AS Reworked,
    Rework_ID       AS ReworkId,
    Hostname
FROM correlations_trial WITH (NOLOCK)
WHERE OUT_Barcode = @FinalLabel
""";

        var result =
            await connection.QueryAsync<TraceabilityRecord>(
                new CommandDefinition(
                    sql,
                    new
                    {
                        FinalLabel = Ansi(finalLabel)
                    },
                    commandTimeout: 300));

        return result.ToList();
    }

    public async Task<List<TraceabilityRecord>>
        GetTraceabilityByTravelTicketAsync(
            string site,
            string travelTicket)
    {
        using var connection =
            _connectionFactory.CreateConnection(site);

        await connection.OpenAsync();

        const string sql =
"""
SELECT DISTINCT
    Ref             AS Reference,
    BC              AS TravelTicketLabel,
    Test            AS Station,
    IN_Barcode_1    AS SecondLabel,
    IN_Barcode_2    AS ThirdTravelTicketLabel,
    IN_Barcode_3    AS FourthTravelTicketLabel,
    OUT_Barcode     AS FinalLabel,
    DateEnd         AS TestDate,
    Rework          AS Reworked,
    Rework_ID       AS ReworkId,
    Hostname
FROM correlations_trial WITH (NOLOCK)
WHERE BC = @TravelTicket
ORDER BY DateEnd ASC
""";

        var result =
            await connection.QueryAsync<TraceabilityRecord>(
                new CommandDefinition(
                    sql,
                    new
                    {
                        TravelTicket = Ansi(travelTicket)
                    },
                    commandTimeout: 300));

        return result.ToList();
    }

    public async Task<List<SolvedErrorRecord>>
        GetErrorsAsync(
            string site,
            string travelTicket)
    {
        using var connection =
            _connectionFactory.CreateConnection(site);

        await connection.OpenAsync();

        System.Diagnostics.Debug.WriteLine(
            $"Searching Errors By Key = [{travelTicket}]");

        const string sql =
"""
SELECT
    Ref             AS Reference,
    Batch,
    Part            AS TravelTicketLabel,
    Worker          AS WorkerId,
    Type            AS ErrorType,
    Counterpart1    AS Tmp01,
    Counterpart2    AS Tmp02,
    Object,
    Wire1,
    Wire2,
    Way,
    DateBegin       AS StartDate,
    DateEnd         AS EndDate,
    TimeU,
    CPV1,
    CPV2,
    CPV3,
    CPV4,
    Hostname
FROM dbo.solvederrors WITH (NOLOCK)
WHERE Part = @TravelTicket
ORDER BY DateBegin ASC
""";

        var result =
            await connection.QueryAsync<SolvedErrorRecord>(
                new CommandDefinition(
                    sql,
                    new
                    {
                        TravelTicket = Ansi(travelTicket)
                    },
                    commandTimeout: 300));

        return result.ToList();
    }

    public async Task<List<ErrorSearchResult>>
        GetEtStationsAsync(
            string site,
            string travelTicket)
    {
        using var connection =
            _connectionFactory.CreateConnection(site);

        await connection.OpenAsync();

        const string sql =
"""
SELECT
    Hostname,
    DateEnd AS TestDate
FROM correlations_trial
WHERE BC = @TravelTicket
AND (
    Test LIKE '%ET%'
    OR Test LIKE '%ELEC%'
    OR Test LIKE '%ELECTRIC%'
)
""";

        var result =
            await connection.QueryAsync<ErrorSearchResult>(
                new CommandDefinition(
                    sql,
                    new
                    {
                        TravelTicket = Ansi(travelTicket)
                    },
                    commandTimeout: 300));

        return result.ToList();
    }

    public async Task<string?> GetStationFamilyAsync(
        string site,
        string hostname,
        DateTime testDate)
    {
        const string sql = @"
            SELECT TOP (1) Bank
            FROM AggregatedCorrelations WITH (NOLOCK)
            WHERE Hostname = @Hostname
              AND RunTimestamp > @TestDate";

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        return await connection.QueryFirstOrDefaultAsync<string>(
            new CommandDefinition(
                sql,
                new { Hostname = Ansi(hostname), TestDate = testDate },
                commandTimeout: 300));
    }

    public async Task<(DateTime DateBegin, DateTime DateEnd)?> GetTestDatesAsync(
        string site,
        string hostname,
        DateTime testDate)
    {
        const string sql = @"
            SELECT TOP (1) DateBegin, DateEnd
            FROM dbo.tests WITH (NOLOCK)
            WHERE DateBegin < @TestDate
              AND Hostname = @Hostname
            ORDER BY DateEnd DESC";

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        var row = await connection.QueryFirstOrDefaultAsync<(DateTime DateBegin, DateTime DateEnd)?>(
            new CommandDefinition(
                sql,
                new { Hostname = Ansi(hostname), TestDate = testDate },
                commandTimeout: 300));

        return row;
    }

    public async Task<List<SolvedErrorRecord>> GetErrorsByDateAsync(
        string site,
        string hostname,
        DateTime dateBegin,
        DateTime dateEnd)
    {
        const string sql = @"
            SELECT
                Ref AS Reference,
                Batch,
                Part AS TravelTicketLabel,
                Worker AS WorkerId,
                Type AS ErrorType,
                Counterpart1 AS Tmp01,
                Counterpart2 AS Tmp02,
                Object,
                Wire1,
                Wire2,
                Way,
                DateBegin AS StartDate,
                DateEnd AS EndDate,
                TimeU,
                CPV1,
                CPV2,
                CPV3,
                CPV4,
                Hostname
            FROM dbo.solvederrors WITH (NOLOCK)
            WHERE Hostname = @Hostname
              AND DateBegin BETWEEN @DateBegin AND @DateEnd
            ORDER BY DateBegin ASC
            OPTION (RECOMPILE)";

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        var result = await connection.QueryAsync<SolvedErrorRecord>(
            new CommandDefinition(
                sql,
                new { Hostname = Ansi(hostname), DateBegin = dateBegin, DateEnd = dateEnd },
                commandTimeout: 300));

        return result.ToList();
    }
    public async Task LogTrackingAsync(
        string serialNumber,
        string site,
        string username,
        DateTime timestamp,
        string additionalInfo,
        string type)
    {
        using var connection = _connectionFactory.CreateTrackingLogConnection();
        if (connection is null)
            return;

        await connection.OpenAsync();

        var parameters = new DynamicParameters();
        parameters.Add("@SerialNumber", serialNumber, DbType.String);
        parameters.Add("@Site", site, DbType.String);
        parameters.Add("@Username", username, DbType.String);
        parameters.Add("@DateTime", timestamp, DbType.DateTime);
        parameters.Add("@AdditionalInfo", additionalInfo, DbType.String);
        parameters.Add("@Type", type, DbType.String);
 parameters.Add("@outer", dbType: DbType.Int32, direction: ParameterDirection.Output);

        await connection.ExecuteAsync(
            new CommandDefinition(
                "sp_InsertTrackingLog",
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: 30));
    }
    public async Task<TrackingStatisticsResult> GetTrackingStatisticsAsync(
        DateTime startDate,
        DateTime endDate,
        string? siteFilter,
        List<string> allowedSites)
    {
        var result = new TrackingStatisticsResult();
        if (allowedSites.Count == 0)
            return result;

        using var connection = _connectionFactory.CreateTrackingLogConnection();
        if (connection is null)
            throw new InvalidOperationException("TrackingLog connection string is not configured.");

        await connection.OpenAsync();

        var endInclusive = endDate.Date.AddDays(1).AddTicks(-1);
        var targetSites = !string.IsNullOrWhiteSpace(siteFilter) && siteFilter != "ALL"
            ? new List<string> { siteFilter }
            : allowedSites;

        const string summarySql = @"
SELECT
    COUNT(*) AS TotalSearches,
    COUNT(DISTINCT NULLIF(LTRIM(RTRIM([Username])), '')) AS DistinctUsersCount
FROM dbo.HT_Tracking_Log WITH (NOLOCK)
WHERE [DateTime] BETWEEN @StartDate AND @EndDate
  AND [Site] IN @TargetSites;";

        var summary = await connection.QueryFirstOrDefaultAsync<TrackingStatisticsResult>(
            new CommandDefinition(
                summarySql,
                new { StartDate = startDate.Date, EndDate = endInclusive, TargetSites = targetSites },
                commandTimeout: 60));

        if (summary is not null)
        {
            result.TotalSearches = summary.TotalSearches;
            result.DistinctUsersCount = summary.DistinctUsersCount;
        }

        const string dailySql = @"
SELECT
    CAST([DateTime] AS DATE) AS [Date],
    COUNT(*) AS TotalCount,
    COUNT(DISTINCT NULLIF(LTRIM(RTRIM([Username])), '')) AS DistinctUsersCount
FROM dbo.HT_Tracking_Log WITH (NOLOCK)
WHERE [DateTime] BETWEEN @StartDate AND @EndDate
  AND [Site] IN @TargetSites
GROUP BY CAST([DateTime] AS DATE)
ORDER BY [Date] ASC;";

        result.DailyStats = (await connection.QueryAsync<DailyTrackingStat>(
            new CommandDefinition(
                dailySql,
                new { StartDate = startDate.Date, EndDate = endInclusive, TargetSites = targetSites },
                commandTimeout: 60))).ToList();

        const string siteSql = @"
SELECT
    ISNULL(NULLIF(LTRIM(RTRIM([Site])), ''), 'Unknown') AS [Site],
    COUNT(*) AS TotalCount,
    COUNT(DISTINCT NULLIF(LTRIM(RTRIM([Username])), '')) AS DistinctUsersCount
FROM dbo.HT_Tracking_Log WITH (NOLOCK)
WHERE [DateTime] BETWEEN @StartDate AND @EndDate
  AND [Site] IN @TargetSites
GROUP BY ISNULL(NULLIF(LTRIM(RTRIM([Site])), ''), 'Unknown')
ORDER BY TotalCount DESC;";

        var sites = (await connection.QueryAsync<SiteTrackingStat>(
            new CommandDefinition(
                siteSql,
                new { StartDate = startDate.Date, EndDate = endInclusive, TargetSites = targetSites },
                commandTimeout: 60))).ToList();

        foreach (var s in sites)
        {
            s.SharePercent = result.TotalSearches > 0
                ? Math.Round(s.TotalCount * 100.0 / result.TotalSearches, 1)
                : 0;
        }
        result.SiteStats = sites;

        const string hourlySql = @"
SELECT
    DATEPART(HOUR, [DateTime]) AS [Hour],
    COUNT(*) AS TotalCount
FROM dbo.HT_Tracking_Log WITH (NOLOCK)
WHERE [DateTime] BETWEEN @StartDate AND @EndDate
  AND [Site] IN @TargetSites
GROUP BY DATEPART(HOUR, [DateTime])
ORDER BY [Hour] ASC;";

        result.HourlyStats = (await connection.QueryAsync<HourlyTrackingStat>(
            new CommandDefinition(
                hourlySql,
                new { StartDate = startDate.Date, EndDate = endInclusive, TargetSites = targetSites },
                commandTimeout: 60))).ToList();

        return result;
    }
    public async Task<List<ProductionRawRecord>> GetProductionDataAsync(
        string site,
        DateTime startDate,
        DateTime endDate)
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
SELECT [Date], [Hour], [Hostname], [Bank], [Ref], [TotalQty]
FROM LatestRows
WHERE rn = 1;";

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        var rows = (await connection.QueryAsync<ProductionRawRecord>(
            new CommandDefinition(
                sql,
                new { StartDate = startDate.Date, EndDate = endDate.Date },
                commandTimeout: 120))).ToList();

        foreach (var row in rows)
        {
            ParseBankHierarchy(row);
        }

        return rows;
    }

    private static void ParseBankHierarchy(ProductionRawRecord row)
    {
        if (string.IsNullOrWhiteSpace(row.Bank))
            return;

        var parts = row.Bank.Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            row.Customer = row.Bank;
            row.Project = "Other";
            row.Family = row.Bank;
            row.Line = "L1";
            return;
        }

        var core = parts[^1].Equals("ET", StringComparison.OrdinalIgnoreCase)
            ? parts[..^1]
            : parts;

        var customerCode = core[0].ToUpperInvariant();
        row.Customer = customerCode switch
        {
            "PSA" or "STL" => "STELLANTIS",
            "TYT" or "TOY" or "TYTA" => "TOYOTA",
            "SUZ" => "SUZUKI",
            "RNLT" or "RENA" or "RSA" or "RNL" or "RNT" => "RENAULT",
            "NIS" or "NISS" or "NSN" => "NISSAN",
            _ => customerCode
        };

        if (core.Length >= 4 && core[^1].StartsWith("L", StringComparison.OrdinalIgnoreCase))
        {
            row.Project = core[1];
            row.Family = string.Join("_", core[2..^1]);
            row.Line = core[^1].ToUpperInvariant();
        }
        else if (core.Length == 3)
        {
            row.Project = core[1];
            row.Family = core[2];
            row.Line = "L1";
        }
        else if (core.Length == 2)
        {
            row.Project = core[1];
            row.Family = "Standard";
            row.Line = "L1";
        }
        else
        {
            row.Project = core.Length > 1 ? core[1] : "Other";
            row.Family = string.Join("_", core.Skip(2));
            row.Line = "L1";
        }
    }
    public async Task<List<TraceabilityRecord>> GetStationHistoryAsync(
        string site,
        string hostname,
        DateTime startDate,
        DateTime endDate)
    {
        const string sql = @"
SELECT
    Ref             AS Reference,
    BC              AS TravelTicketLabel,
    Test            AS Station,
    IN_Barcode_1    AS SecondLabel,
    IN_Barcode_2    AS ThirdTravelTicketLabel,
    IN_Barcode_3    AS FourthTravelTicketLabel,
    OUT_Barcode     AS FinalLabel,
    DateEnd         AS TestDate,
    Rework          AS Reworked,
    Rework_ID       AS ReworkId,
    Hostname
FROM correlations_trial WITH (NOLOCK)
WHERE Hostname LIKE @Hostname
  AND [DateEnd] >= @StartDate
  AND [DateEnd] < @EndDate
ORDER BY DateEnd DESC;";

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        var result = await connection.QueryAsync<TraceabilityRecord>(
            new CommandDefinition(
                sql,
                new { Hostname = Ansi(hostname.Trim()), StartDate = startDate, EndDate = endDate },
                commandTimeout: 180));

        return result.ToList();
    }

    public async Task<List<HostnameLookupItem>> FindHostnamesByBarcodeAsync(
        string site,
        string searchMode,
        string searchValue)
    {
        var column = searchMode switch
        {
            "SN" => "OUT_Barcode",
            "REF" => "Ref",
            _ => "BC"
        };

        var sql = $@"
SELECT DISTINCT
    Hostname,
    Test AS Station
FROM correlations_trial WITH (NOLOCK)
WHERE {column} = @SearchValue
  AND Hostname IS NOT NULL
ORDER BY Hostname ASC;";

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        var result = await connection.QueryAsync<HostnameLookupItem>(
            new CommandDefinition(
                sql,
                new { SearchValue = Ansi(searchValue.Trim()) },
                commandTimeout: 120));

        return result.ToList();
    }

    public async Task<List<HostnameLookupItem>> FindHostnamesBySiteBanksAsync(string site)
    {
        const string sql = @"
SELECT DISTINCT
    Hostname,
    Bank
FROM dbo.AggregatedCorrelations WITH (NOLOCK)
WHERE [Date] >= DATEADD(DAY, -90, CAST(GETDATE() AS DATE))
  AND [Bank] IS NOT NULL
  AND [Bank] LIKE '%[_]%'
ORDER BY Hostname ASC;";

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        var rows = (await connection.QueryAsync<HostnameLookupItem>(
            new CommandDefinition(sql, commandTimeout: 120))).ToList();

        foreach (var row in rows)
        {
            ParseBankWithStationType(row);
        }

        return rows;
    }

    private static void ParseBankWithStationType(HostnameLookupItem row)
    {
        if (string.IsNullOrWhiteSpace(row.Bank))
            return;

        var parts = row.Bank.Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            row.Customer = row.Bank;
            row.Project = "Other";
            row.Family = row.Bank;
            row.Line = "L1";
            row.Station = "Other (OT)";
            return;
        }

        var rawStation = parts[^1].Trim().ToUpperInvariant();
        row.Station = rawStation switch
        {
            "ET" => "Electrical Test (ET)",
            "CT" => "Clip Test (CT)",
            "TM" => "Torque Machine (TM)",
            "VT" => "Vision Test (VT)",
            "OT" => "Other (OT)",
            _ => parts[^1].Trim()
        };

        var core = parts[..^1];
        var customerCode = core[0].ToUpperInvariant();
        row.Customer = customerCode switch
        {
            "PSA" or "STL" => "STELLANTIS",
            "TYT" or "TOY" => "TOYOTA",
            "SUZ" => "SUZUKI",
            "RNLT" or "RENA" or "RSA" or "RNL" or "RNT" => "RENAULT",
            "NIS" or "NISS" or "NSN" => "NISSAN",
            _ => customerCode
        };

        if (core.Length >= 4 && core[^1].StartsWith("L", StringComparison.OrdinalIgnoreCase))
        {
            row.Project = core[1];
            row.Family = string.Join("_", core[2..^1]);
            row.Line = core[^1].ToUpperInvariant();
        }
        else if (core.Length == 3)
        {
            row.Project = core[1];
            row.Family = core[2];
            row.Line = "L1";
        }
        else if (core.Length == 2)
        {
            row.Project = core[1];
            row.Family = "Standard";
            row.Line = "L1";
        }
        else
        {
            row.Project = core.Length > 1 ? core[1] : "Other";
            row.Family = string.Join("_", core.Skip(2));
            row.Line = "L1";
        }
    }
    public async Task<List<SolvedErrorRecord>> GetErrorsByKeysAsync(
        string site,
        List<string> travelTickets,
        DateTime? minDate = null,
        DateTime? maxDate = null)
    {
        var keys = travelTickets
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (keys.Count == 0)
            return new List<SolvedErrorRecord>();

        var dateClause = (minDate.HasValue && maxDate.HasValue)
            ? "AND DateBegin BETWEEN @MinDate AND @MaxDate"
            : string.Empty;

        var sql = $@"
SELECT
    Ref             AS Reference,
    Batch,
    Part            AS TravelTicketLabel,
    Worker          AS WorkerId,
    Type            AS ErrorType,
    Counterpart1    AS Tmp01,
    Counterpart2    AS Tmp02,
    Object,
    Wire1,
    Wire2,
    Way,
    DateBegin       AS StartDate,
    DateEnd         AS EndDate,
    TimeU,
    CPV1,
    CPV2,
    CPV3,
    CPV4,
    Hostname
FROM dbo.solvederrors WITH (NOLOCK)
WHERE Part IN @Keys
  {dateClause}
ORDER BY DateBegin ASC
OPTION (RECOMPILE);";

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        var result = await connection.QueryAsync<SolvedErrorRecord>(
            new CommandDefinition(
                sql,
                new { Keys = keys.Select(Ansi).ToList(), MinDate = minDate, MaxDate = maxDate },
                commandTimeout: 300));

        return result.ToList();
    }
    public async Task<List<StationDefectRecord>> GetStationDefectsAsync(
        string site,
        string hostname,
        DateTime startDate,
        DateTime endDate)
    {
        const string sql = @"
WITH Err AS (
    SELECT
        Ref             AS Reference,
        Batch,
        Part            AS TravelTicketLabel,
        Worker          AS WorkerId,
        Type            AS ErrorType,
        Counterpart1    AS Tmp01,
        Counterpart2    AS Tmp02,
        Object,
        Wire1,
        Wire2,
        Way,
        DateBegin       AS StartDate,
        DateEnd         AS EndDate,
        TimeU,
        CPV1,
        CPV2,
        CPV3,
        CPV4,
        Hostname
    FROM dbo.solvederrors WITH (NOLOCK)
    WHERE Hostname = @Hostname
      AND DateBegin BETWEEN @StartDate AND @EndDate
),
Corr AS (
    SELECT
        BC,
        OUT_Barcode,
        DateEnd
    FROM dbo.correlations_trial WITH (NOLOCK)
    WHERE Hostname = @Hostname
      AND DateEnd BETWEEN @StartDate AND DATEADD(HOUR, 6, @EndDate)
      AND OUT_Barcode IS NOT NULL
      AND OUT_Barcode <> ''
)
SELECT
    e.Reference,
    e.Batch,
    e.TravelTicketLabel,
    fl.OUT_Barcode AS FinalLabel,
    e.WorkerId,
    e.ErrorType,
    e.Tmp01,
    e.Tmp02,
    e.Object,
    e.Wire1,
    e.Wire2,
    e.Way,
    e.StartDate,
    e.EndDate,
    e.TimeU,
    e.CPV1,
    e.CPV2,
    e.CPV3,
    e.CPV4,
    e.Hostname
FROM Err e
OUTER APPLY (
    SELECT TOP (1) c.OUT_Barcode
    FROM Corr c
    WHERE c.BC = e.TravelTicketLabel
    ORDER BY
        CASE WHEN c.DateEnd >= e.EndDate THEN 0 ELSE 1 END,
        ABS(DATEDIFF(SECOND, e.EndDate, c.DateEnd))
) fl
ORDER BY e.StartDate DESC
OPTION (RECOMPILE);";

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        var result = await connection.QueryAsync<StationDefectRecord>(
            new CommandDefinition(
                sql,
                new { Hostname = Ansi(hostname.Trim()), StartDate = startDate, EndDate = endDate },
                commandTimeout: 180));

        return result.ToList();
    }
    public async Task<EtTestOverview?> GetTestOverviewAsync(
        string site,
        string hostname,
        DateTime testDate)
    {
        const string sql = @"
SELECT TOP (1)
    DateBegin,
    DateEnd,
    ISNULL(State, 0) AS State,
    Hostname,
    Bank
FROM dbo.tests WITH (NOLOCK)
WHERE DateBegin < @TestDate
  AND Hostname = @Hostname
ORDER BY DateEnd DESC;";

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        return await connection.QueryFirstOrDefaultAsync<EtTestOverview>(
            new CommandDefinition(
                sql,
                new { Hostname = Ansi(hostname), TestDate = testDate },
                commandTimeout: 120));
    }
    public async Task<List<EtTestOverview>> GetTestsByKeysAsync(
        string site,
        List<string> keys,
        DateTime? minDate = null,
        DateTime? maxDate = null)
    {
        var cleanKeys = keys
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (cleanKeys.Count == 0)
            return new List<EtTestOverview>();

        var ansiKeys = cleanKeys.Select(Ansi).ToList();
        var dateClause = (minDate.HasValue && maxDate.HasValue)
            ? "AND DateBegin BETWEEN @MinDate AND @MaxDate"
            : string.Empty;

        using var connection = _connectionFactory.CreateConnection(site);
        await connection.OpenAsync();

        var partSql = $@"
SELECT
    DateBegin,
    DateEnd,
    ISNULL(State, 0) AS State,
    Hostname,
    Bank
FROM dbo.tests WITH (NOLOCK)
WHERE Part IN @Keys
  {dateClause}
ORDER BY DateBegin ASC
OPTION (RECOMPILE);";

        var results = (await connection.QueryAsync<EtTestOverview>(
            new CommandDefinition(
                partSql,
                new { Keys = ansiKeys, MinDate = minDate, MaxDate = maxDate },
                commandTimeout: 60))).ToList();

        if (results.Count == 0)
        {
            var batchSql = $@"
SELECT
    DateBegin,
    DateEnd,
    ISNULL(State, 0) AS State,
    Hostname,
    Bank
FROM dbo.tests WITH (NOLOCK)
WHERE Batch IN @Keys
  {dateClause}
ORDER BY DateBegin ASC
OPTION (RECOMPILE);";

            results = (await connection.QueryAsync<EtTestOverview>(
                new CommandDefinition(
                    batchSql,
                    new { Keys = ansiKeys, MinDate = minDate, MaxDate = maxDate },
                    commandTimeout: 60))).ToList();
        }

        // Only for the rare 1% where DateEnd is empty/invalid: fetch NextRow.DateBegin for that single Hostname
        foreach (var row in results)
        {
            if (row.DateEnd < row.DateBegin || row.DateEnd.Year < 2000)
            {
                const string nextSql = @"
SELECT TOP (1) DateBegin
FROM dbo.tests WITH (NOLOCK)
WHERE Hostname = @Hostname
  AND DateBegin > @DateBegin
ORDER BY DateBegin ASC;";

                var nextBegin = await connection.QueryFirstOrDefaultAsync<DateTime?>(
                    new CommandDefinition(
                        nextSql,
                        new { Hostname = Ansi(row.Hostname), row.DateBegin },
                        commandTimeout: 30));

                row.DateEnd = nextBegin ?? row.DateBegin.AddMinutes(30);
            }
        }

        return results;
    }
}