using KuyumSmart.Domain.Counterparties;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CounterpartyNoteConfiguration : IEntityTypeConfiguration<CounterpartyNote>
{
    public void Configure(EntityTypeBuilder<CounterpartyNote> builder)
    {
        builder.Property(n => n.Body).HasMaxLength(2000);

        // The notes tab reads newest-first for one customer; index-ordered Top-N.
        builder.HasIndex(n => new { n.CounterpartyId, n.Created });

        // No statement was found to read this, but its PROD history is short: plans before 2026-10-08 name it
        // IX_CustomerNotes_IsDeleted. The index audit 30 days after release decides it (#239).
        builder.HasIndex(n => n.IsDeleted);
    }
}
