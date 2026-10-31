using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Tests.Counterparties;

/// <summary>
/// A card and a tag keep the key of their name with every change of it, folded as a user reads it, so no writer has to
/// remember it.
/// </summary>
public class NameKeyTests
{
    [Fact]
    public void A_cards_search_key_follows_its_name()
    {
        var card = new Counterparty { FullName = "Ahmet Yılmaz" };
        Assert.Equal("ahmet yilmaz", card.NameSearchKey);

        card.FullName = "ŞÜKRÜ IŞIK";

        Assert.Equal("sukru isik", card.NameSearchKey);
    }

    [Fact]
    public void A_tags_key_follows_its_name()
    {
        var tag = new CounterpartyTag { Name = "VIP" };
        Assert.Equal("vip", tag.NameKey);

        tag.Name = "Düzenli Müşteri";

        Assert.Equal("duzenli musteri", tag.NameKey);
    }

    /// <summary>
    /// A letter that comes apart into more than one, as a Hangul syllable does, cannot carry a key past the name's own
    /// length.
    /// </summary>
    [Fact]
    public void A_key_is_never_longer_than_its_name_may_be()
    {
        var card = new Counterparty { FullName = new string('한', Counterparty.FullNameMaxLength) };
        var tag = new CounterpartyTag { Name = new string('한', CounterpartyTag.NameMaxLength) };

        Assert.Equal(Counterparty.FullNameMaxLength, card.NameSearchKey.Length);
        Assert.Equal(CounterpartyTag.NameMaxLength, tag.NameKey.Length);
    }
}
