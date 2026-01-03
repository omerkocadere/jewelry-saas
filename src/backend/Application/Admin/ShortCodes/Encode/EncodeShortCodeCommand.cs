namespace KuyumSmart.Application.Admin.ShortCodes.Encode;

/// <summary>
/// Request to encode TenantId + ProductId into a ShortCode.
/// SuperAdmin-only utility for debugging/testing ShortCode generation.
/// </summary>
public record EncodeShortCodeCommand(int TenantId, int ProductId) : ICommand<string>;

public class EncodeShortCodeCommandHandler(IShortCodeService shortCodeService)
    : ICommandHandler<EncodeShortCodeCommand, string>
{
    public Task<Result<string>> Handle(EncodeShortCodeCommand request, CancellationToken cancellationToken)
    {
        try
        {
            var shortCode = shortCodeService.Encode(request.TenantId, request.ProductId);
            return Task.FromResult(Result.Success(shortCode));
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return Task.FromResult(
                Result.Failure<string>(Error.Validation("ShortCode.Encode.InvalidInput", ex.Message))
            );
        }
        catch (Exception ex)
        {
            return Task.FromResult(
                Result.Failure<string>(
                    Error.Failure("ShortCode.Encode.Failed", $"ShortCode oluşturma başarısız: {ex.Message}")
                )
            );
        }
    }
}
