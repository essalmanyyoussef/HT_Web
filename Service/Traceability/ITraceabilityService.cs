using HT_Web.Models.Traceability;

namespace HT_Web.Services.Traceability;

public interface ITraceabilityService
{
 Task<TraceabilitySearchResult> SearchAsync(
 TraceabilitySearchRequest request, CancellationToken cancellationToken = default);

 Task<TraceabilitySearchResult> SearchProcessHistoryAsync(
 TraceabilitySearchRequest request, Action<int>? onStage = null, CancellationToken cancellationToken = default);

 Task<List<SolvedErrorRecord>> SearchErrorsAsync(
 TraceabilitySearchRequest request,
 List<TraceabilityRecord> processHistory,
 List<string> searchKeys,
 List<EtTestOverview>? cachedEtWindows = null, CancellationToken cancellationToken = default);
}