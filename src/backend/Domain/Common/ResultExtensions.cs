namespace KuyumSmart.Domain.Common;

/// <summary>
/// Railway-oriented programming extensions for Result monad.
/// Organized by operation type: Ensure → Map → Bind → Tap → OnFailure
/// Each section contains overloads for: Result<T>, Task<Result<T>>, Task<Result>
/// </summary>
public static class ResultExtensions
{
    // ===========================
    // Ensure - Validation
    // ===========================

    public static Result<T> Ensure<T>(this Result<T> result, Func<T, bool> predicate, Error error)
    {
        if (result.IsFailure)
        {
            return result;
        }

        return predicate(result.Value) ? result : Result.Failure<T>(error);
    }

    // ===========================
    // Map - Transform inner value
    // ===========================

    public static Result<TOut> Map<TIn, TOut>(this Result<TIn> result, Func<TIn, TOut> mappingFunc)
    {
        return result.IsSuccess ? Result.Success(mappingFunc(result.Value)) : Result.Failure<TOut>(result.Error);
    }

    public static async Task<Result<TOut>> Map<TIn, TOut>(
        this Task<Result<TIn>> resultTask,
        Func<TIn, TOut> mappingFunc
    )
    {
        var result = await resultTask;
        return result.IsSuccess ? mappingFunc(result.Value) : Result.Failure<TOut>(result.Error);
    }

    // ===========================
    // Bind - Chain operations that return Result
    // ===========================

    // Result<T> → Result<TOut> (uses input)
    public static async Task<Result<TOut>> Bind<TIn, TOut>(this Result<TIn> result, Func<TIn, Task<Result<TOut>>> func)
    {
        return result.IsSuccess ? await func(result.Value) : Result.Failure<TOut>(result.Error);
    }

    // Task<Result<T>> → Result<TOut> (uses input)
    public static async Task<Result<TOut>> Bind<TIn, TOut>(
        this Task<Result<TIn>> resultTask,
        Func<TIn, Task<Result<TOut>>> func
    )
    {
        var result = await resultTask;
        return result.IsSuccess ? await func(result.Value) : Result.Failure<TOut>(result.Error);
    }

    // Task<Result<T>> → Result<TOut> (ignores input - for when parameter not needed)
    public static async Task<Result<TOut>> Bind<TIn, TOut>(
        this Task<Result<TIn>> resultTask,
        Func<Task<Result<TOut>>> func
    )
    {
        var result = await resultTask;
        return result.IsSuccess ? await func() : Result.Failure<TOut>(result.Error);
    }

    // Task<Result> → Result (non-generic chain)
    public static async Task<Result> Bind(this Task<Result> resultTask, Func<Task<Result>> func)
    {
        var result = await resultTask;
        return result.IsSuccess ? await func() : result;
    }

    // Task<Result> → Result<T> (transition from non-generic to generic)
    public static async Task<Result<T>> Bind<T>(this Task<Result> resultTask, Func<Task<Result<T>>> func)
    {
        var result = await resultTask;
        return result.IsSuccess ? await func() : Result.Failure<T>(result.Error);
    }

    // Task<Result<T>> → Result (sync function): result IS-A Result, so return it directly when not success
    public static async Task<Result> Bind<T>(this Task<Result<T>> resultTask, Func<T, Result> func)
    {
        var result = await resultTask;
        return result.IsSuccess ? func(result.Value) : result;
    }

    // ===========================
    // Tap - Side effects without changing the value
    // ===========================

    public static async Task<Result<T>> Tap<T>(this Result<T> result, Func<T, Task> action)
    {
        if (result.IsSuccess)
        {
            await action(result.Value);
        }

        return result;
    }

    public static async Task<Result<T>> Tap<T>(this Task<Result<T>> resultTask, Func<T, Task> action)
    {
        var result = await resultTask;

        if (result.IsSuccess)
        {
            await action(result.Value);
        }

        return result;
    }

    // ===========================
    // OnFailure - Error handling
    // ===========================

    // With error parameter
    public static async Task<Result<T>> OnFailure<T>(this Result<T> result, Func<Error, Task> action)
    {
        if (result.IsFailure)
        {
            await action(result.Error);
        }

        return result;
    }

    public static async Task<Result<T>> OnFailure<T>(this Task<Result<T>> resultTask, Func<Error, Task> action)
    {
        var result = await resultTask;

        if (result.IsFailure)
        {
            await action(result.Error);
        }

        return result;
    }

    // Without error parameter (for cleanup actions that don't need error details)
    public static async Task<Result<T>> OnFailure<T>(this Task<Result<T>> resultTask, Func<Task> action)
    {
        var result = await resultTask;

        if (result.IsFailure)
        {
            await action();
        }

        return result;
    }

    public static async Task<Result> OnFailure(this Task<Result> resultTask, Func<Task> action)
    {
        var result = await resultTask;

        if (result.IsFailure)
        {
            await action();
        }

        return result;
    }
}
