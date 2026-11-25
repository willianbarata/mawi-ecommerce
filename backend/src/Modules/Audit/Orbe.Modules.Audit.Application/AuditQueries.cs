using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Audit.Application;

public sealed record AuditEntryDto(Guid Id, DateTimeOffset OccurredAt, Guid? UserId, string Action, string EntityType, string? EntityId, string Summary, string? Data, string? IpAddress);

public interface IAuditQueries
{
    Task<PagedResult<AuditEntryDto>> SearchAsync(string? action, string? entityType, string? entityId, DateTimeOffset? from, DateTimeOffset? to, PageRequest page, CancellationToken cancellationToken);
}

public sealed record SearchAuditQuery(string? Action, string? EntityType, string? EntityId, DateTimeOffset? From, DateTimeOffset? To, int Page = 1, int PageSize = 50)
    : IQuery<PagedResult<AuditEntryDto>>;

internal sealed class SearchAuditHandler(IAuditQueries queries) : IQueryHandler<SearchAuditQuery, PagedResult<AuditEntryDto>>
{
    public async Task<Result<PagedResult<AuditEntryDto>>> Handle(SearchAuditQuery request, CancellationToken cancellationToken) =>
        await queries.SearchAsync(request.Action, request.EntityType, request.EntityId, request.From, request.To, new PageRequest(request.Page, request.PageSize), cancellationToken);
}
