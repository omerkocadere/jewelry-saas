using KuyumSmart.Application.BankAccounts.Common;
using KuyumSmart.Application.BankAccounts.DeleteBankAccount;
using KuyumSmart.Application.BankAccounts.GetBankAccountBalances;
using KuyumSmart.Application.BankAccounts.GetBankAccounts;
using KuyumSmart.Application.BankAccounts.SaveBankAccount;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// The tenant's bank accounts — where a havale lands.
/// </summary>
/// <remarks>
/// Read by anyone at the counter, because the transfer tender needs the picker. Written by an admin:
/// it is the tenant's banking, not a seller's.
/// </remarks>
public sealed class BankAccounts : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetBankAccounts, string.Empty)
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<IReadOnlyList<BankAccountDto>>(StatusCodes.Status200OK);

        var admin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        // Behind the admin policy rather than beside the picker above: naming an account and knowing
        // what is in it are two questions, and only the second is the owner's alone.
        admin
            .MapGet(GetBankAccountBalances, "balances")
            .Produces<IReadOnlyList<BankAccountBalanceDto>>(StatusCodes.Status200OK);

        admin
            .MapPost(SaveBankAccount, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        admin
            .MapPut(UpdateBankAccount, "{id:int}")
            .Produces<int>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        admin
            .MapDelete(DeleteBankAccount, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // Named by an existing fiş. The tenant closes it instead.
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>Every bank account, closed ones flagged</summary>
    internal static async Task<IResult> GetBankAccounts(ISender sender)
    {
        var result = await sender.Send(new GetBankAccountsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Every bank account with what stands in it</summary>
    internal static async Task<IResult> GetBankAccountBalances(ISender sender)
    {
        var result = await sender.Send(new GetBankAccountBalancesQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Add a bank account</summary>
    internal static async Task<IResult> SaveBankAccount(SaveBankAccountCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = null });

        return result.Match(id => Results.Created($"/api/BankAccounts/{id}", id), CustomResults.Problem);
    }

    /// <summary>Rename, re-IBAN or close a bank account</summary>
    internal static async Task<IResult> UpdateBankAccount(int id, SaveBankAccountCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Remove a bank account no document names</summary>
    internal static async Task<IResult> DeleteBankAccount(int id, ISender sender)
    {
        var result = await sender.Send(new DeleteBankAccountCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
