using KuyumSmart.Domain.Counterparties;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CounterpartySpecialDateConfiguration : IEntityTypeConfiguration<CounterpartySpecialDate>
{
    public void Configure(EntityTypeBuilder<CounterpartySpecialDate> builder)
    {
        builder.Property(d => d.Label).HasMaxLength(100);

        // Month and Day are PERSISTED computed columns, not application state.
        //
        // A birthday recurs, so the reminder cannot be a date range: on 25 December a 10 January
        // birthday is sixteen days away and a range query returns nothing. SpecialDateWindow turns
        // the window into a set of month/day pairs instead, and this index is what makes matching
        // them a seek rather than a scan with DATEPART evaluated per row.
        //
        // Stored (not virtual) because a non-persisted computed column cannot be indexed in a way
        // the optimiser will seek on here. The database owns both values; nothing in C# writes them.
        builder.Property(d => d.Month).HasComputedColumnSql("DATEPART(month, [Date])", stored: true);
        builder.Property(d => d.Day).HasComputedColumnSql("DATEPART(day, [Date])", stored: true);

        builder.HasIndex(d => new { d.TenantId, d.Month, d.Day });
        builder.HasIndex(d => new { d.CounterpartyId, d.Kind });
    }
}
