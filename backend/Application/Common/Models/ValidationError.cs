namespace KuyumSmart.Application.Common.Models;

public sealed record ValidationError : Error
{
    public ValidationError(Error[] errors)
        : base("Validation!", "One or more validation errors occurred", ErrorType.Validation)
    {
        Errors = errors;
    }

    public Error[] Errors { get; }
}
