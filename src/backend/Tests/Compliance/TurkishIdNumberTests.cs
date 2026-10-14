using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Tests.Compliance;

public class TurkishIdNumberTests
{
    [Theory]
    [InlineData("10000000146")] // a well-known valid test number
    [InlineData("12345678950")]
    public void AValidNumber_Passes(string number) => Assert.True(TurkishIdNumber.IsValid(number));

    [Theory]
    [InlineData("1234567890")]
    [InlineData("0010013214")] // a leading zero is a digit of a VKN, unlike a TCKN's
    [InlineData("4790011374")]
    [InlineData("8590107883")]
    [InlineData("1111111114")]
    public void AValidVkn_Passes(string number) => Assert.True(TurkishIdNumber.IsValidVkn(number));

    [Theory]
    [InlineData("1234567891")] // wrong check digit
    [InlineData("123456789")] // nine digits
    [InlineData("12345678900")] // eleven digits is a TCKN's length
    [InlineData("123456789a")]
    [InlineData(null)]
    [InlineData("")]
    public void AnInvalidVkn_Fails(string? number) => Assert.False(TurkishIdNumber.IsValidVkn(number));

    [Theory]
    [InlineData("1234567890")] // a VKN
    [InlineData("12345678950")] // the TCKN a sole proprietor is taxed under
    public void ATaxNumber_IsAVkn_OrTheTcknASoleProprietorIsTaxedUnder(string number) =>
        Assert.True(TurkishIdNumber.IsValidTaxNumber(number));

    [Theory]
    [InlineData("1234567891")]
    [InlineData("12345678901")]
    [InlineData("12345")]
    [InlineData(null)]
    public void NothingElse_IsATaxNumber(string? number) => Assert.False(TurkishIdNumber.IsValidTaxNumber(number));

    [Theory]
    [InlineData("12345678901")] // wrong check digits
    [InlineData("02345678950")] // first digit zero
    [InlineData("1234567895")] // ten digits
    [InlineData("1234567895a")]
    [InlineData(null)]
    [InlineData("")]
    public void AnInvalidNumber_Fails(string? number) => Assert.False(TurkishIdNumber.IsValid(number));
}
