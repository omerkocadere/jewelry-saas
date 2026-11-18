using KuyumSmart.Domain.Counterparties;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CounterpartyConfiguration : IEntityTypeConfiguration<Counterparty>
{
    public void Configure(EntityTypeBuilder<Counterparty> builder)
    {
        builder.Property(c => c.FullName).HasMaxLength(Counterparty.FullNameMaxLength);
        // Folded before it is stored, and the term the same way before it is sent, so the database compares them exactly:
        // the Turkish collation would keep "i" and "ı" apart, which the fold has already made one.
        builder
            .Property(c => c.NameSearchKey)
            .HasMaxLength(Counterparty.FullNameMaxLength)
            .UseCollation("Latin1_General_100_BIN2");
        builder.Property(c => c.PhoneNumber).HasMaxLength(30);
        builder.Property(c => c.Email).HasMaxLength(256);
        builder.Property(c => c.NationalId).HasMaxLength(11);
        builder.Property(c => c.TaxNumber).HasMaxLength(20);
        builder.Property(c => c.TaxOffice).HasMaxLength(100);
        builder.Property(c => c.Address).HasMaxLength(500);
        builder.Property(c => c.City).HasMaxLength(100);
        builder.Property(c => c.Notes).HasMaxLength(2000);

        // What MASAK's identification asks of a card beyond the fields above (Tedbirler Yön. md. 6/1, 7/1).
        builder.Property(c => c.TradeRegistryNumber).HasMaxLength(50);
        builder.Property(c => c.ActivitySubject).HasMaxLength(200);
        builder.ComplexProperty(c => c.Identity, identity => ConfigureDetails(identity));
        builder.ComplexProperty(
            c => c.Representative,
            representative =>
            {
                representative.Property(r => r.FullName).HasMaxLength(200);
                representative.Property(r => r.NationalId).HasMaxLength(11);
                representative.Property(r => r.Address).HasMaxLength(500);
                representative.ComplexProperty(r => r.Details, details => ConfigureDetails(details));
            }
        );

        // The counter finds a returning customer by phone, so two live cards must not share one.
        // Filtered: a number frees up when the card it was on is soft-deleted.
        builder
            .HasIndex(c => new { c.TenantId, c.PhoneNumber })
            .IsUnique()
            .HasFilter("[PhoneNumber] IS NOT NULL AND [IsDeleted] = 0");

        // Name search is the other way in, and the list defaults to it. It carries the key the search box reads
        // (CounterpartyQueryExtensions.WhereMatchesSearch), so a search reads the tenant's names here and looks up only the
        // cards that match, as it did when it read FullName.
        builder.HasIndex(c => new { c.TenantId, c.FullName }).IncludeProperties(c => c.NameSearchKey);

        // Customer lists page newest-first; index-ordered Top-N, mirroring Product/TransferRequest.
        builder.HasIndex(c => new { c.TenantId, c.Created });

        // Restrict, deliberately not Cascade: the account fronts a financial ledger, and no hard
        // delete of a customer card may take it along silently. Customer deletion is soft —
        // DeleteCounterpartyCommand refuses while any balance is open — so this FK exists to stop the
        // one path that bypasses that guard, a raw hard delete, from reaching the books.
        builder
            .HasOne(c => c.CurrentAccount)
            .WithOne(a => a.Counterparty)
            .HasForeignKey<Domain.CurrentAccounts.CurrentAccount>(a => new { a.TenantId, a.CounterpartyId })
            .HasPrincipalKey<Counterparty>(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasMany(c => c.SpecialDates)
            .WithOne(d => d.Counterparty)
            .HasForeignKey(d => new { d.TenantId, d.CounterpartyId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasMany(c => c.Measurements)
            .WithOne(m => m.Counterparty)
            .HasForeignKey(m => new { m.TenantId, m.CounterpartyId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasMany(c => c.CounterpartyNotes)
            .WithOne(n => n.Counterparty)
            .HasForeignKey(n => new { n.TenantId, n.CounterpartyId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Cascade);
        // Its tag links (CounterpartyTagLinkConfiguration) carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(c => new { c.TenantId, c.Id });

        // A tenant's count can intersect this with a TenantId index under the tenant filter's equality, as the AI Studio
        // library's does. PROD has no history of that plan yet: the index audit 30 days after release decides it (#239).
        builder.HasIndex(c => c.IsDeleted);
    }

    private static void ConfigureDetails(ComplexPropertyBuilder<IdentityDetails> details)
    {
        details.Property(d => d.Nationality).HasMaxLength(100);
        details.Property(d => d.BirthPlace).HasMaxLength(100);
        details.Property(d => d.DocumentNumber).HasMaxLength(50);
        details.Property(d => d.Occupation).HasMaxLength(200);
    }
}
