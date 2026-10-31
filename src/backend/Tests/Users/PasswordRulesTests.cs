using FluentValidation;
using KuyumSmart.Application.Tenants.Create;
using KuyumSmart.Application.Users.ChangePassword;
using KuyumSmart.Application.Users.Create;
using KuyumSmart.Application.Users.CreateSuperAdmin;
using KuyumSmart.Application.Users.Login;
using KuyumSmart.Application.Users.Register;
using KuyumSmart.Application.Users.ResetPassword;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Users;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Users;

/// <summary>
/// Every way a password is set holds it to one rule, the login's: a password the login would refuse could never be
/// used, so no entry point may set one. The limit is <see cref="PasswordRules.MaxLength"/>, and the login is held to it
/// too.
/// </summary>
public class PasswordRulesTests
{
    private static readonly FakeLocalizer Localizer = new();

    /// <summary>Whether <paramref name="validator"/> refuses <paramref name="command"/> on <paramref name="property"/>.</summary>
    private static bool Refuses<T>(IValidator<T> validator, T command, string property) =>
        validator.Validate(command).Errors.Any(e => e.PropertyName == property);

    /// <summary>Each entry point that sets a password, asked about a password of <c>length</c> characters.</summary>
    public static TheoryData<string> EntryPoints => ["create-user", "register", "reset", "create-tenant", "create-superadmin", "change-password"];

    private static bool RefusesAt(string entryPoint, int length)
    {
        var password = new string('a', length);
        return entryPoint switch
        {
            "create-user" => Refuses(
                new CreateUserCommandValidator(Localizer),
                new CreateUserCommand("u@example.com", password, "Ada", "Lovelace", null, Roles.TenantAdmin, null),
                nameof(CreateUserCommand.Password)
            ),
            "register" => Refuses(
                new RegisterUserCommandValidator(Localizer),
                new RegisterUserCommand("Kuyum", "Merkez", "u@example.com", password),
                nameof(RegisterUserCommand.Password)
            ),
            "reset" => Refuses(
                new ResetUserPasswordCommandValidator(Localizer),
                new ResetUserPasswordCommand("7", password),
                nameof(ResetUserPasswordCommand.NewPassword)
            ),
            "create-tenant" => Refuses(
                new CreateTenantCommandValidator(Localizer),
                new CreateTenantCommand(
                    "Kuyum",
                    "Merkez",
                    "u@example.com",
                    password,
                    null,
                    null,
                    DisplayCurrency.TRY,
                    1,
                    BillingCycle.Monthly,
                    1,
                    false
                ),
                nameof(CreateTenantCommand.AdminPassword)
            ),
            "create-superadmin" => Refuses(
                new CreateSuperAdminCommandValidator(Localizer),
                new CreateSuperAdminCommand("u@example.com", password, "Ada", "Lovelace"),
                nameof(CreateSuperAdminCommand.Password)
            ),
            "change-password" => Refuses(
                new ChangePasswordCommandValidator(Localizer),
                new ChangePasswordCommand("eski-sifre", password),
                nameof(ChangePasswordCommand.NewPassword)
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(entryPoint)),
        };
    }

    [Theory]
    [MemberData(nameof(EntryPoints))]
    public void A_password_over_the_logins_limit_is_refused(string entryPoint)
    {
        Assert.False(RefusesAt(entryPoint, PasswordRules.MaxLength), $"{entryPoint} refuses a password the login accepts.");
        Assert.True(RefusesAt(entryPoint, PasswordRules.MaxLength + 1), $"{entryPoint} sets a password the login refuses.");
    }

    [Theory]
    [MemberData(nameof(EntryPoints))]
    public void A_password_under_six_characters_is_refused(string entryPoint)
    {
        Assert.False(RefusesAt(entryPoint, PasswordRules.MinLength));
        Assert.True(RefusesAt(entryPoint, PasswordRules.MinLength - 1));
    }

    /// <summary>The limit is the login's: it accepts exactly what every entry point may set, and no floor.</summary>
    [Fact]
    public void The_login_accepts_what_may_be_set_and_nothing_longer()
    {
        var login = new LoginCommandValidator();

        Assert.False(Refuses(login, new LoginCommand("u@example.com", new string('a', PasswordRules.MaxLength)), "Password"));
        Assert.True(Refuses(login, new LoginCommand("u@example.com", new string('a', PasswordRules.MaxLength + 1)), "Password"));
        Assert.False(Refuses(login, new LoginCommand("u@example.com", "abc"), "Password"));
    }
}
