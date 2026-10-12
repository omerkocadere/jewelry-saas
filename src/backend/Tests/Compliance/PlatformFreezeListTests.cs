using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Application.Compliance.Platform.GetFreezeListOverview;
using KuyumSmart.Application.Compliance.Platform.SearchFreezeList;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static KuyumSmart.Tests.TestSupport.FakeFreezeListSource;

namespace KuyumSmart.Tests.Compliance;

public class SearchFreezeListQueryValidatorTests
{
    private static readonly SearchFreezeListQueryValidator Validator = new(new FakeLocalizer());

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData(" a ")]
    public async Task Search_RefusesATermShorterThanTwoLetters(string term)
    {
        var result = await Validator.TestValidateAsync(new SearchFreezeListQuery { Term = term });

        result.ShouldHaveValidationErrorFor(x => x.Term);
    }

    [Fact]
    public async Task Search_ReadsAnAbsentTermAsEmpty_SoABodyWithNullIsRefusedNotCrashed()
    {
        // A JSON body can say {"term": null} whatever the property's declared type.
        var result = await Validator.TestValidateAsync(new SearchFreezeListQuery { Term = null! });

        result.ShouldHaveValidationErrorFor(x => x.Term);
    }

    [Fact]
    public async Task Search_AcceptsATwoLetterTerm()
    {
        var result = await Validator.TestValidateAsync(new SearchFreezeListQuery { Term = "ah" });

        result.ShouldNotHaveAnyValidationErrors();
    }
}

[Collection(SqlServerCollection.Name)]
public class PlatformFreezeListTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeFreezeListSource _source = new();
    private readonly ManualTimeProvider _clock = new(Start);

    public Task InitializeAsync()
    {
        _source.Answer =
        [
            Row(1, "AHMET ÖRNEK", "12345678901"),
            Row(2, "KURDISH RED MOON"),
            .. Enumerable.Range(3, 8).Select(i => Row(i, $"KISI {i} SOYAD")),
        ];
        return FreezeListRefresherTests.ResetAsync(fixture);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private FreezeListRefresher Refresher(ApplicationDbContext db) =>
        new(db, _source, _clock, Options.Create(new FreezeListOptions()), NullLogger<FreezeListRefresher>.Instance);

    private async Task RefreshAsync()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
    }

    [RequiresDockerFact]
    public async Task TheOverview_ShowsTheStatusAndTheVersionsNewestFirst()
    {
        await RefreshAsync();
        _source.Answer = [.. _source.Answer, Row(99, "YENI KISI")];
        _clock.Advance(TimeSpan.FromMinutes(30));
        await RefreshAsync();

        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        var overview = (
            await new GetFreezeListOverviewQueryHandler(db).Handle(
                new GetFreezeListOverviewQuery(),
                CancellationToken.None
            )
        ).Value;

        Assert.Equal(Start.AddMinutes(30), overview.LastConfirmedAt);
        Assert.Equal(0, overview.ConsecutiveFailures);
        Assert.Null(overview.LastError);
        Assert.Equal([11, 10], overview.Versions.Select(v => v.EntryCount).ToArray());
        Assert.True(overview.Versions[0].Id > overview.Versions[1].Id);
        Assert.Equal(10, overview.Versions[1].DomesticCount);
    }

    [RequiresDockerFact]
    public async Task Search_FindsByNumberAndByName()
    {
        await RefreshAsync();
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        var handler = new SearchFreezeListQueryHandler(db, new FreezeListIndexCache());

        var byNumber = (
            await handler.Handle(new SearchFreezeListQuery { Term = "12345678901" }, CancellationToken.None)
        ).Value;
        var byName = (
            await handler.Handle(new SearchFreezeListQuery { Term = "red moo" }, CancellationToken.None)
        ).Value;

        Assert.Equal(1, Assert.Single(byNumber).SourceNumber);
        Assert.Equal(2, Assert.Single(byName).SourceNumber);
    }
}
