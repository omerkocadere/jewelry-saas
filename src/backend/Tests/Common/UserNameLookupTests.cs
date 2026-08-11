using KuyumSmart.Application.Common.UserNames;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// Covers what happens to a name once its account is gone. The query half — lifting the soft-delete
/// filter off Users and nothing else — needs a database; the resolution rules live here.
/// </summary>
public class UserNameLookupTests
{
    private sealed class AuditRow : IAuditUserNames, ISellerUserName
    {
        public int? CreatedBy { get; init; }
        public string? CreatedByFullName { get; set; }
        public bool CreatedByIsDeleted { get; set; }
        public int? LastModifiedBy { get; init; }
        public string? LastModifiedByFullName { get; set; }
        public bool LastModifiedByIsDeleted { get; set; }
        public int? SoldByUserId { get; init; }
        public bool SoldByUserIsDeleted { get; set; }
    }

    private static UserNameLookup Lookup(params UserRef[] rows) => new(rows.ToDictionary(r => r.Id));

    [Fact]
    public void Enrich_FillsBothAuditFields()
    {
        var lookup = Lookup(new UserRef(1, "Ayşe Yılmaz", false), new UserRef(2, "Mehmet Demir", true));
        var row = new AuditRow { CreatedBy = 1, LastModifiedBy = 2 };

        lookup.Enrich([row]);

        Assert.Equal("Ayşe Yılmaz", row.CreatedByFullName);
        Assert.False(row.CreatedByIsDeleted);
        Assert.Equal("Mehmet Demir", row.LastModifiedByFullName);
        Assert.True(row.LastModifiedByIsDeleted);
    }

    [Fact]
    public void Enrich_MarksOnlyTheDeletedSide()
    {
        var lookup = Lookup(new UserRef(1, "Gone", true), new UserRef(2, "Here", false));
        var row = new AuditRow { CreatedBy = 1, LastModifiedBy = 2 };

        lookup.Enrich([row]);

        Assert.True(row.CreatedByIsDeleted);
        Assert.False(row.LastModifiedByIsDeleted);
    }

    [Fact]
    public void Enrich_LeavesMissesUntouched()
    {
        var row = new AuditRow { CreatedBy = 42, LastModifiedBy = null };

        UserNameLookup.Empty.Enrich([row]);

        Assert.Null(row.CreatedByFullName);
        Assert.False(row.CreatedByIsDeleted);
        Assert.Null(row.LastModifiedByFullName);
        Assert.False(row.LastModifiedByIsDeleted);
    }

    [Fact]
    public void Enrich_AlsoFillsTheSellerFlag_ButNeverTheName()
    {
        var lookup = Lookup(new UserRef(1, "Gone", true));
        var row = new AuditRow { SoldByUserId = 1 };

        lookup.Enrich([row]);

        Assert.True(row.SoldByUserIsDeleted);
    }

    // ============================================================
    // Get / GetOrNull — the single-pair shape used by DTOs that carry one UserDisplay
    // ============================================================

    [Fact]
    public void Get_ReturnsTheNameAndDeletedFlagTogether()
    {
        var lookup = Lookup(new UserRef(1, "Ayşe Yılmaz", IsDeleted: true));

        var result = lookup.Get(1);

        Assert.Equal("Ayşe Yılmaz", result.DisplayName);
        Assert.True(result.IsDeleted);
    }

    [Fact]
    public void Get_FallsBackToEmptyName_ForAnUnknownId()
    {
        var lookup = Lookup(new UserRef(1, "Ayşe Yılmaz", IsDeleted: false));

        Assert.Equal(new UserDisplay(string.Empty, false), lookup.Get(99));
        Assert.Equal(new UserDisplay(string.Empty, false), lookup.Get(null));
    }

    [Fact]
    public void GetOrNull_IsNull_ForAnUnknownId()
    {
        var lookup = Lookup(new UserRef(1, "Ayşe Yılmaz", IsDeleted: false));

        Assert.Null(lookup.GetOrNull(99));
        Assert.Null(lookup.GetOrNull(null));
    }

    [Fact]
    public void GetOrNull_ReturnsTheNameAndDeletedFlagTogether()
    {
        var lookup = Lookup(new UserRef(1, "Gone", IsDeleted: true));

        Assert.Equal(new UserDisplay("Gone", true), lookup.GetOrNull(1));
    }

    // ============================================================
    // The display-name rule — mirrored by the ToUserRef expression EF translates
    // ============================================================

    [Fact]
    public void Format_PrefersTheFullName()
    {
        Assert.Equal("Ayşe Yılmaz", UserNameExtensions.Format("Ayşe", "Yılmaz", "ayse", "ayse@example.com"));
    }

    [Fact]
    public void Format_FallsBackThroughUserNameThenEmail()
    {
        Assert.Equal("ayse", UserNameExtensions.Format(null, null, "ayse", "ayse@example.com"));
        Assert.Equal("ayse@example.com", UserNameExtensions.Format(" ", " ", null, "ayse@example.com"));
        Assert.Equal(string.Empty, UserNameExtensions.Format(null, null));
    }

    [Fact]
    public void Format_TrimsAHalfMissingName()
    {
        Assert.Equal("Ayşe", UserNameExtensions.Format("Ayşe", null, "ayse"));
        Assert.Equal("Yılmaz", UserNameExtensions.Format(null, "Yılmaz", "ayse"));
    }
}
