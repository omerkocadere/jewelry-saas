using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Application.Compliance.Reviews;

namespace KuyumSmart.Application.Compliance.Platform.SearchFreezeList;

/// <summary>The platform screen's search box: a number, or any part of a name, over the list as it is held now.</summary>
public sealed record SearchFreezeListQuery : IQuery<List<FreezeListEntryDto>>
{
    /// <summary>Trimmed on the way in, so the length the validator checks is the length that is searched.</summary>
    /// <remarks>A JSON body can say <c>null</c> whatever the declared type, so an absent term reads as empty.</remarks>
    public string Term
    {
        get;
        init => field = (value ?? string.Empty).Trim();
    } = string.Empty;
}

internal sealed class SearchFreezeListQueryHandler(IApplicationDbContext context, FreezeListIndexCache cache)
    : IQueryHandler<SearchFreezeListQuery, List<FreezeListEntryDto>>
{
    private const int Limit = 50;

    public async Task<Result<List<FreezeListEntryDto>>> Handle(
        SearchFreezeListQuery request,
        CancellationToken cancellationToken
    )
    {
        var index = await cache.GetAsync(context, cancellationToken);
        return index
            .Search(request.Term, Limit)
            .Select(entry => new FreezeListEntryDto(
                entry.SourceNumber,
                entry.Section,
                entry.FullName,
                entry.OtherNames,
                entry.IdentityText,
                entry.Nationality,
                entry.BirthDate,
                entry.BirthPlace,
                entry.MotherName,
                entry.FatherName,
                entry.Organization,
                entry.Decision
            ))
            .ToList();
    }
}
