using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace KuyumSmart.Api.Extensions;

/// <summary>
/// Extends <see cref="IEndpointRouteBuilder"/> with convenience overloads used inside
/// <see cref="IEndpointGroup.Map"/>. Each method wraps the standard ASP.NET Core
/// <c>Map{Verb}</c> call and automatically derives the endpoint name from the handler's
/// method name, which becomes the OpenAPI <c>operationId</c> and is used for typed
/// client generation (Orval).
/// <para>
/// Summary and description come from the handler's XML doc comment (<c>&lt;summary&gt;</c>,
/// <c>&lt;remarks&gt;</c>), which the OpenAPI source generator reads at compile time. It skips private
/// members without a word, so a handler must be <c>internal</c>; these overloads refuse anything else
/// at startup rather than let an endpoint lose its documentation silently.
/// </para>
/// <para>
/// <c>pattern</c> is optional for GET and POST (collection-level operations that typically
/// have no route parameter) but required for PUT, PATCH, and DELETE (resource-level
/// operations that almost always target a specific item by ID, e.g. <c>"{id}"</c>).
/// </para>
/// </summary>
public static class EndpointRouteBuilderExtensions
{
    public static RouteHandlerBuilder MapGet(
        this IEndpointRouteBuilder builder,
        Delegate handler,
        [StringSyntax("Route")] string pattern = ""
    )
    {
        EnsureDocumentableHandler(handler);

        return builder.MapGet(pattern, handler).WithName(handler.Method.Name);
    }

    public static RouteHandlerBuilder MapPost(
        this IEndpointRouteBuilder builder,
        Delegate handler,
        [StringSyntax("Route")] string pattern = ""
    )
    {
        EnsureDocumentableHandler(handler);

        return builder.MapPost(pattern, handler).WithName(handler.Method.Name);
    }

    public static RouteHandlerBuilder MapPut(
        this IEndpointRouteBuilder builder,
        Delegate handler,
        [StringSyntax("Route")] string pattern
    )
    {
        EnsureDocumentableHandler(handler);

        return builder.MapPut(pattern, handler).WithName(handler.Method.Name);
    }

    public static RouteHandlerBuilder MapPatch(
        this IEndpointRouteBuilder builder,
        Delegate handler,
        [StringSyntax("Route")] string pattern
    )
    {
        EnsureDocumentableHandler(handler);

        return builder.MapPatch(pattern, handler).WithName(handler.Method.Name);
    }

    public static RouteHandlerBuilder MapDelete(
        this IEndpointRouteBuilder builder,
        Delegate handler,
        [StringSyntax("Route")] string pattern
    )
    {
        EnsureDocumentableHandler(handler);

        return builder.MapDelete(pattern, handler).WithName(handler.Method.Name);
    }

    private static void EnsureDocumentableHandler(Delegate handler)
    {
        var method = handler.Method;
        var isCompilerGenerated =
            method.IsDefined(typeof(CompilerGeneratedAttribute), false)
            || (method.DeclaringType?.IsDefined(typeof(CompilerGeneratedAttribute), false) ?? false);

        if (isCompilerGenerated)
            throw new ArgumentException(
                "Anonymous methods (lambdas) are not supported. Use a named method.",
                nameof(handler)
            );

        // Mirrors the accessibility filter of the OpenAPI XML comment generator: public, internal or
        // protected internal. Anything narrower compiles and runs, and publishes no summary.
        if (!(method.IsPublic || method.IsAssembly || method.IsFamilyOrAssembly))
            throw new ArgumentException(
                $"Endpoint handler '{method.DeclaringType?.Name}.{method.Name}' must be internal: the OpenAPI "
                    + "generator ignores the XML doc comment of a private method.",
                nameof(handler)
            );
    }
}
