using KuyumSmart.Application.Counterparties.CreateCounterparty;
using KuyumSmart.Application.Counterparties.UpdateCounterparty;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.Compliance;

/// <summary>
/// A card is screened when it is saved — and never held for it: only the sale and the invoice a card is used in are
/// transactions. (The fiş's and the invoice's own wiring is tested beside their other tests.)
/// </summary>
[Collection(SqlServerCollection.Name)]
public class ScreeningWiringTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Morning = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private static CreateCounterpartyCommand NewCard(string name, string? nationalId) =>
        new(
            name,
            CounterpartyType.Individual,
            CounterpartyRole.Customer,
            null,
            null,
            nationalId,
            null,
            null,
            null,
            null,
            null,
            false,
            null
        );

    private static UpdateCounterpartyCommand Edit(int id, string name, string? nationalId, string? city = null) =>
        new(
            id,
            name,
            CounterpartyType.Individual,
            CounterpartyRole.Customer,
            null,
            null,
            nationalId,
            null,
            null,
            null,
            city,
            null,
            null
        );

    [RequiresDockerFact]
    public async Task ANewCard_IsScreened_AndSavedEvenWhenHeld()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var user = FakeCurrentUser.OnTenant(tenant);
        var screening = FakeScreening.Holding();
        await using var db = fixture.CreateContext(user);

        var created = await new CreateCounterpartyCommandHandler(
            db,
            user,
            new FixedTimeProvider(Morning),
            screening,
            NullLogger<CreateCounterpartyCommandHandler>.Instance
        ).Handle(NewCard("Ahmet Örnek", "12345678901"), CancellationToken.None);

        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        Assert.Equal([(created.Value, ScreeningTrigger.CardSaved)], screening.Calls);
        Assert.True(await db.Counterparties.AnyAsync(c => c.Id == created.Value));
    }

    [RequiresDockerFact]
    public async Task AnEmptyBoxOnACardWithNoNumber_IsNotAChangeOfWhoItIs()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var user = FakeCurrentUser.OnTenant(tenant);
        int cardId;
        await using (var seed = fixture.CreateContext(user))
        {
            var card = new Counterparty
            {
                TenantId = tenant,
                FullName = "Ayşe Yılmaz",
                Type = CounterpartyType.Individual,
                Role = CounterpartyRole.Customer,
                NationalId = null,
            };
            seed.Counterparties.Add(card);
            await seed.SaveChangesAsync();
            cardId = card.Id;
        }

        var screening = FakeScreening.Holding();
        await using var db = fixture.CreateContext(user);

        // The form sends "" for a box nobody typed in; the card has held null all along.
        var saved = await new UpdateCounterpartyCommandHandler(
            db,
            user,
            screening,
            NullLogger<UpdateCounterpartyCommandHandler>.Instance
        ).Handle(Edit(cardId, "Ayşe Yılmaz", nationalId: "", city: "Ankara"), CancellationToken.None);

        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        Assert.Empty(screening.Calls);
    }

    [RequiresDockerFact]
    public async Task AnEditedCard_IsScreenedOnlyWhenItsNameOrNumbersChange()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var user = FakeCurrentUser.OnTenant(tenant);
        int cardId;
        await using (var seed = fixture.CreateContext(user))
        {
            var card = new Counterparty
            {
                TenantId = tenant,
                FullName = "Ayşe Yılmaz",
                Type = CounterpartyType.Individual,
                Role = CounterpartyRole.Customer,
                NationalId = "11111111110",
            };
            seed.Counterparties.Add(card);
            await seed.SaveChangesAsync();
            cardId = card.Id;
        }

        var screening = FakeScreening.Holding();

        async Task SaveAsync(UpdateCounterpartyCommand edit)
        {
            await using var db = fixture.CreateContext(user);
            var saved = await new UpdateCounterpartyCommandHandler(
                db,
                user,
                screening,
                NullLogger<UpdateCounterpartyCommandHandler>.Instance
            ).Handle(edit, CancellationToken.None);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        }

        // Something that is not who the card is: not screened.
        await SaveAsync(Edit(cardId, "Ayşe Yılmaz", "11111111110", city: "Ankara"));
        Assert.Empty(screening.Calls);

        await SaveAsync(Edit(cardId, "Ayşe Yılmaz", "22222222220", city: "Ankara"));
        Assert.Single(screening.Calls);

        await SaveAsync(Edit(cardId, "Ayşe Yılmazoğlu", "22222222220", city: "Ankara"));
        Assert.Equal(2, screening.Calls.Count);
        Assert.All(screening.Calls, call => Assert.Equal((cardId, ScreeningTrigger.CardSaved), call));
    }
}
