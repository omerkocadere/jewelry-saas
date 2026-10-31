using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using FluentValidation;
using KuyumSmart.Application.Common.Interfaces.Localization;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Application.TenantInvoicing.SavePayFlexAccount;
using KuyumSmart.Application.Users.ChangePassword;
using KuyumSmart.Application.Users.Login;
using KuyumSmart.Domain.Users;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Users;

/// <summary>
/// Every way a password is set holds it to one rule, the login's: a password the login would refuse could never be
/// used, so no entry point may set one. The limit is <see cref="PasswordRules.MaxLength"/>, the login is held to it too,
/// and the Angular forms carry the same two numbers.
/// </summary>
/// <remarks>
/// The entry points are found, not listed: every command whose property is named for a password sets one, unless it
/// is one of the few that only match one (<see cref="Matched"/>). A command added tomorrow is checked the day it lands.
/// </remarks>
public class PasswordRulesTests
{
    /// <summary>Password properties that are matched or belong to someone else, never set as an account's password.</summary>
    private static readonly HashSet<(Type Command, string Property)> Matched =
    [
        // The sign-in matches the password it is given; its ceiling is the rule's, tested below.
        (typeof(LoginCommand), nameof(LoginCommand.Password)),
        // The owner proves who they are with the password they have.
        (typeof(ChangePasswordCommand), nameof(ChangePasswordCommand.CurrentPassword)),
        // PayFlex's own credential for the tenant's institution, not an account of the app.
        (typeof(SaveTenantPayFlexAccountCommand), nameof(SaveTenantPayFlexAccountCommand.Password)),
    ];

    /// <summary>Every command property that sets an account's password.</summary>
    private static IEnumerable<(Type Command, PropertyInfo Property)> EntryPoints() =>
        typeof(ICommandMarker)
            .Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(ICommandMarker)))
            .SelectMany(type =>
                type.GetProperties()
                    .Where(property =>
                        property.PropertyType == typeof(string)
                        && property.Name.EndsWith("Password", StringComparison.Ordinal)
                        && !Matched.Contains((type, property.Name))
                    )
                    .Select(property => (type, property))
            );

    public static TheoryData<string> EntryPointNames =>
        [.. EntryPoints().Select(entry => $"{entry.Command.FullName}.{entry.Property.Name}")];

    [Fact]
    public void Every_known_entry_point_is_found()
    {
        string[] known =
        [
            "CreateUserCommand.Password",
            "RegisterUserCommand.Password",
            "ResetUserPasswordCommand.NewPassword",
            "CreateTenantCommand.AdminPassword",
            "CreateSuperAdminCommand.Password",
            "ChangePasswordCommand.NewPassword",
        ];
        var found = EntryPoints().Select(entry => $"{entry.Command.Name}.{entry.Property.Name}").ToHashSet();

        Assert.All(known, name => Assert.Contains(name, found));
    }

    [Theory]
    [MemberData(nameof(EntryPointNames))]
    public async Task A_password_over_the_logins_limit_is_refused(string entryPoint)
    {
        Assert.False(await RefusesAsync(entryPoint, PasswordRules.MaxLength), $"{entryPoint} refuses a password the login accepts.");
        Assert.True(await RefusesAsync(entryPoint, PasswordRules.MaxLength + 1), $"{entryPoint} sets a password the login refuses.");
    }

    [Theory]
    [MemberData(nameof(EntryPointNames))]
    public async Task A_password_under_the_minimum_is_refused(string entryPoint)
    {
        Assert.False(await RefusesAsync(entryPoint, PasswordRules.MinLength));
        Assert.True(await RefusesAsync(entryPoint, PasswordRules.MinLength - 1));
    }

    /// <summary>The limit is the login's: it accepts exactly what every entry point may set, and no floor.</summary>
    [Fact]
    public async Task The_login_accepts_what_may_be_set_and_nothing_longer()
    {
        var login = new LoginCommandValidator();

        Assert.True((await login.ValidateAsync(new LoginCommand("u@example.com", new string('a', PasswordRules.MaxLength)))).IsValid);
        Assert.False((await login.ValidateAsync(new LoginCommand("u@example.com", new string('a', PasswordRules.MaxLength + 1)))).IsValid);
        Assert.True((await login.ValidateAsync(new LoginCommand("u@example.com", "abc"))).IsValid);
    }

    /// <summary>
    /// The Angular forms hold the same two numbers, in one place: <c>core/constants/password.constants.ts</c>, which
    /// <c>newPassword()</c> and the profile read.
    /// </summary>
    [Fact]
    public void The_Angular_forms_hold_the_same_two_numbers()
    {
        var constants = File.ReadAllText(
            Path.Combine(RepositoryRoot.Path, "src", "angular", "src", "app", "core", "constants", "password.constants.ts")
        );

        Assert.Equal(PasswordRules.MinLength, ClientConstant(constants, "PASSWORD_MIN_LENGTH"));
        Assert.Equal(PasswordRules.MaxLength, ClientConstant(constants, "PASSWORD_MAX_LENGTH"));

        // And the shared rule reads them rather than a number of its own.
        var validators = File.ReadAllText(
            Path.Combine(RepositoryRoot.Path, "src", "angular", "src", "app", "shared", "forms", "validators.ts")
        );
        var newPassword = Regex.Match(validators, @"export function newPassword\([^)]*\)[^{]*\{(?<body>[^}]*)\}");
        Assert.True(newPassword.Success, "newPassword() is gone from shared/forms/validators.ts.");
        Assert.Contains("minLength(path, PASSWORD_MIN_LENGTH)", newPassword.Groups["body"].Value, StringComparison.Ordinal);
        Assert.Contains("maxLength(path, PASSWORD_MAX_LENGTH)", newPassword.Groups["body"].Value, StringComparison.Ordinal);
    }

    private static int ClientConstant(string source, string name)
    {
        var declaration = Regex.Match(source, $@"export const {name}\s*=\s*(?<value>[0-9_]+)\s*;");
        Assert.True(declaration.Success, $"password.constants.ts no longer declares {name}.");
        return int.Parse(declaration.Groups["value"].Value.Replace("_", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Whether the command's validator refuses a password of <paramref name="length"/> characters, on that property.
    /// The command's other members are left empty: only the password's own messages are read.
    /// </summary>
    private static async Task<bool> RefusesAsync(string entryPoint, int length)
    {
        var (command, property) = EntryPoints().Single(entry => $"{entry.Command.FullName}.{entry.Property.Name}" == entryPoint);

        var services = new ServiceCollection().AddSingleton<ILocalizer>(new FakeLocalizer()).BuildServiceProvider();
        var validatorTypes = typeof(ICommandMarker)
            .Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IValidator<>).MakeGenericType(command)))
            .ToArray();
        Assert.True(validatorTypes.Length > 0, $"{command.Name} sets a password and has no validator to hold it to the rule.");

        var constructor = command.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        var arguments = constructor.GetParameters().Select(ArgumentFor).ToArray();
        var instance = constructor.Invoke(arguments);

        object? ArgumentFor(ParameterInfo parameter)
        {
            if (string.Equals(parameter.Name, property.Name, StringComparison.OrdinalIgnoreCase))
                return new string('a', length);
            if (parameter.ParameterType == typeof(string))
                return string.Empty;
            return parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
        }

        foreach (var validatorType in validatorTypes)
        {
            var validator = (IValidator)ActivatorUtilities.CreateInstance(services, validatorType);
            var context = (IValidationContext)Activator.CreateInstance(typeof(ValidationContext<>).MakeGenericType(command), instance)!;
            var result = await validator.ValidateAsync(context);
            if (result.Errors.Any(error => error.PropertyName == property.Name))
                return true;
        }

        return false;
    }
}
