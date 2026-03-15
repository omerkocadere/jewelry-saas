using KuyumSmart.Application.Admin.ShortCodes;

namespace KuyumSmart.Application.Admin.ShortCodes.Decode;

/// <summary>
/// Response DTO for decoded ShortCode.
/// </summary>
public record DecodedShortCodeDto(int TenantId, int ProductId);

/// <summary>
/// Request to decode a ShortCode into TenantId + ProductId.
/// SuperAdmin-only utility for debugging/testing ShortCode decoding.
/// </summary>
public record DecodeShortCodeCommand(string ShortCode) : ICommand<DecodedShortCodeDto>;

public class DecodeShortCodeCommandHandler(IShortCodeService shortCodeService)
    : ICommandHandler<DecodeShortCodeCommand, DecodedShortCodeDto>
{
    public Task<Result<DecodedShortCodeDto>> Handle(DecodeShortCodeCommand request, CancellationToken cancellationToken)
    {
        try
        {
            var (tenantId, productId) = shortCodeService.Decode(request.ShortCode);
            return Task.FromResult(Result.Success(new DecodedShortCodeDto(tenantId, productId)));
        }
        catch (ArgumentException)
        {
            return Task.FromResult(Result.Failure<DecodedShortCodeDto>(ShortCodeErrors.DecodeInvalidFormat));
        }
        catch (Exception)
        {
            return Task.FromResult(Result.Failure<DecodedShortCodeDto>(ShortCodeErrors.DecodeFailed));
        }
    }
}
