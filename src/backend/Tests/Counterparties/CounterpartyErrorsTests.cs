using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Tests.Counterparties;

public class CounterpartyErrorsTests
{
    [Fact]
    public void ThePhoneNumber_IsInTheTranslatedSentence_AndNotInTheLine_TheLogWrites()
    {
        var error = CounterpartyErrors.PhoneAlreadyExists("+905551112233");

        // What LoggingBehaviour writes is the developer message with the arguments applied.
        Assert.DoesNotContain("905551112233", error.ApplyArgs(error.DeveloperMessage));
        // The three translations still take it as {0}.
        Assert.Equal(["+905551112233"], error.MessageArgs);
    }
}
