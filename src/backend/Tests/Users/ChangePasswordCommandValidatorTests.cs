using KuyumSmart.Application.Users.ChangePassword;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Users;

/// <summary>
/// The password change holds the new password to the app's own rules: at least six characters, as every password the
/// app sets, and no longer than the login accepts, or the account could never sign in with it. The current password is
/// matched, not authored, so it is only required.
/// </summary>
public class ChangePasswordCommandValidatorTests
{
    private static readonly ChangePasswordCommandValidator Validator = new(new FakeLocalizer());

    private static Dictionary<string, string[]> Refused(ChangePasswordCommand command) =>
        Validator
            .Validate(command)
            .Errors.GroupBy(e => e.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

    [Fact]
    public void A_six_character_password_is_accepted() =>
        Assert.Empty(Refused(new ChangePasswordCommand("eski", "abcdef")));

    [Fact]
    public void Both_passwords_are_required()
    {
        var refused = Refused(new ChangePasswordCommand("", ""));

        Assert.Equal(["Validation.Password.Required"], refused[nameof(ChangePasswordCommand.CurrentPassword)]);
        Assert.Equal(["Validation.Password.Required"], refused[nameof(ChangePasswordCommand.NewPassword)]);
    }

    [Fact]
    public void A_new_password_under_six_characters_is_refused() =>
        Assert.Equal(
            ["Validation.Password.MinLength"],
            Refused(new ChangePasswordCommand("eski-sifre", "abcde"))[nameof(ChangePasswordCommand.NewPassword)]
        );

    /// <summary>The login refuses a password over 256 characters; one set here could never be used.</summary>
    [Fact]
    public void A_new_password_the_login_would_refuse_is_refused()
    {
        Assert.Empty(Refused(new ChangePasswordCommand("eski-sifre", new string('a', 256))));
        Assert.Contains(
            nameof(ChangePasswordCommand.NewPassword),
            Refused(new ChangePasswordCommand("eski-sifre", new string('a', 257))).Keys
        );
    }

    /// <summary>
    /// The current password has no length rule: one set before the six-character policy must still open the screen
    /// that replaces it.
    /// </summary>
    [Fact]
    public void A_short_current_password_is_still_a_current_password() =>
        Assert.Empty(Refused(new ChangePasswordCommand("abc", "yeni-sifre")));
}
