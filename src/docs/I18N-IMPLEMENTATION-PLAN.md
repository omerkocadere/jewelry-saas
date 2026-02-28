# Multi-Language (i18n) Implementation Plan — TR / EN / DE

> **Date**: 2026-02-27  
> **Revised**: 2026-02-28 (JSON migration, post-review fixes)  
> **Last Updated**: 2026-06-21 (Phase 8 completed with `injectT()` pattern)  
> **Status**: In Progress — Phase 8 Complete  
> **Branch**: `localization`  
> **Languages**: Turkish (tr), English (en), German (de)

---

## Table of Contents

1. [Executive Summary](#1-executive-summary)
2. [Architecture Decision: Hybrid Localization](#2-architecture-decision-hybrid-localization)
3. [Current State Analysis](#3-current-state-analysis)
4. [Phase 1 — Backend: User Language Preference](#phase-1--backend-user-language-preference)
5. [Phase 2 — Backend: Server-Side Localization Infrastructure](#phase-2--backend-server-side-localization-infrastructure)
6. [Phase 3 — Backend: Domain Error Localization](#phase-3--backend-domain-error-localization)
7. [Phase 4 — Backend: FluentValidation Localization](#phase-4--backend-fluentvalidation-localization)
8. [Phase 5 — Backend: Identity Error Localization](#phase-5--backend-identity-error-localization)
9. [Phase 6 — Frontend: Transloco Setup & Language Service](#phase-6--frontend-transloco-setup--language-service)
10. [Phase 7 — Frontend: Accept-Language Interceptor & PrimeNG Locale](#phase-7--frontend-accept-language-interceptor--primeng-locale)
11. [Phase 8 — Frontend: Core & Shared Component Translation](#phase-8--frontend-core--shared-component-translation)
12. [Phase 9 — Frontend: Feature Component Translation](#phase-9--frontend-feature-component-translation)
13. [Phase 10 — Frontend: Profile Language Selector & Login Page Selector](#phase-10--frontend-profile-language-selector--login-page-selector)
14. [Phase 11 — NSwag Regeneration & Integration Testing](#phase-11--nswag-regeneration--integration-testing)
15. [Important Design Decisions & Constraints](#important-design-decisions--constraints)
16. [Language Detection Flow](#language-detection-flow)
17. [File Inventory](#file-inventory)
18. [Translation Key Convention](#translation-key-convention)
19. [Verification Checklist](#verification-checklist)

---

## 1. Executive Summary

KuyumSmart is currently **100% hardcoded Turkish** — zero i18n infrastructure exists on either backend or frontend. This plan adds full Turkish, English, and German language support using a **hybrid localization** approach where:

- **Backend** localizes error messages, validation messages, and identity errors server-side using JSON resource files + `IStringLocalizer` + `Accept-Language` header (via [`My.Extensions.Localization.Json`](https://github.com/hishamco/My.Extensions.Localization.Json) — [officially referenced by Microsoft Learn](https://learn.microsoft.com/aspnet/core/fundamentals/localization-extensibility?view=aspnetcore-10.0#localization-resources))
- **Frontend** localizes UI text (labels, buttons, menus, placeholders, tooltips) client-side using `@jsverse/transloco`

This ensures that **any future client** (Android, iOS, 3rd-party integration) automatically receives localized API responses without duplicating translation work.

**Scope**: UI text, error messages, validation messages, and identity errors. Database content (product names, store names, user-entered data) is NOT translated — see [Important Design Decisions](#important-design-decisions--constraints).

**Fallback Language**: English. If a user's browser language is unsupported (e.g., Polish, Japanese), the app displays in English.

---

## 2. Architecture Decision: Hybrid Localization

### Why Not Client-Only (Error Code-Based)?

| Scenario               | Client-Only                                | Hybrid (Chosen)                       |
| ---------------------- | ------------------------------------------ | ------------------------------------- |
| Angular web app        | ✅ Translates error codes                  | ✅ Backend response already localized |
| Android app (future)   | ❌ Must duplicate ~100+ error translations | ✅ Gets localized errors from API     |
| iOS app (future)       | ❌ Must duplicate ~100+ error translations | ✅ Gets localized errors from API     |
| 3rd-party API consumer | ❌ Gets raw English codes only             | ✅ Gets localized via Accept-Language |
| New error added        | ❌ Must update ALL clients                 | ✅ Update backend JSON only           |

### How Major SaaS Platforms Handle This

| Platform                      | API Error Messages                              | UI Text                                       |
| ----------------------------- | ----------------------------------------------- | --------------------------------------------- |
| **Stripe**                    | English only (error codes for programmatic use) | Client-side                                   |
| **Azure**                     | English only at REST level                      | Client-side                                   |
| **Shopify**                   | English only                                    | Client-side (Storefront: server-side content) |
| **KuyumSmart** (Our Approach) | **Server-side localized** via Accept-Language   | **Client-side** via Transloco                 |

> **Why we differ from Stripe/GitHub**: They are API-first companies with thousands of diverse clients. KuyumSmart is a B2B SaaS with controlled clients — server-side localization prevents duplicate translation work as new clients (mobile, etc.) are added.

### Responsibility Matrix

| What                            | Who Translates | Mechanism                                                          |
| ------------------------------- | -------------- | ------------------------------------------------------------------ |
| Domain error descriptions       | **Backend**    | JSON + `IStringLocalizer`                                          |
| FluentValidation messages       | **Backend**    | FluentValidation `LanguageManager` + `IStringLocalizer` for custom |
| ASP.NET Identity errors         | **Backend**    | `LocalizedIdentityErrorDescriber` + JSON                           |
| UI labels, buttons, menu items  | **Frontend**   | `@jsverse/transloco` + JSON files                                  |
| PrimeNG component labels        | **Frontend**   | PrimeNG `translation` API                                          |
| Date/number/currency formatting | **Frontend**   | Angular `LOCALE_ID` + `registerLocaleData`                         |
| Route titles                    | **Frontend**   | Transloco `TranslocoTitleStrategy`                                 |

---

## 3. Current State Analysis

### Backend — Hardcoded Strings Inventory

| Category                          | File(s)                                                                                                                                                       | Count                       | Language |
| --------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------- | -------- |
| Domain errors                     | `ProductErrors.cs`, `UserErrors.cs`, `ImpersonationErrors.cs`, `StoreErrors.cs`, `TenantErrors.cs`, `SubscriptionErrors.cs`, `TenantCategorySettingErrors.cs` | **~93**                     | Turkish  |
| Domain errors                     | `ExchangeRateErrors.cs`, `PaymentErrors.cs`                                                                                                                   | **~14**                     | English  |
| FluentValidation `.WithMessage()` | 25 validator files                                                                                                                                            | **~85 Turkish, ~9 English** | Mixed    |
| Identity errors                   | `TurkishIdentityErrorDescriber.cs`                                                                                                                            | **~20**                     | Turkish  |
| Sentinel errors                   | `Error.None`, `Error.NullValue`, `ValidationError`                                                                                                            | **3**                       | English  |
| **Total**                         |                                                                                                                                                               | **~224**                    |          |

### Frontend — Hardcoded Strings Inventory

| Category                   | File(s)                                                                | Count    |
| -------------------------- | ---------------------------------------------------------------------- | -------- |
| Component templates (HTML) | 37 HTML files across features/, shared/, core/                         | **~200** |
| Helper services            | `confirm-dialog.helper.ts`, `toast.helper.ts`, `validation.helper.ts`  | **~35**  |
| State/Utils                | `subscription.store.ts`, `subscription.utils.ts`, `product-helpers.ts` | **~35**  |
| Layout                     | `menu-items.ts`, `app-shell.ts`                                        | **~25**  |
| Interceptors               | `api-error-handler-service.ts`, `error.store.ts`                       | **~8**   |
| Routes                     | `app.routes.ts` (titles)                                               | **7**    |
| Config                     | `app.config.ts` (LOCALE_ID), `app.html` (dialog buttons)               | **4**    |
| **Total**                  |                                                                        | **~314** |

### Existing i18n Infrastructure

| Component                               | Exists?                |
| --------------------------------------- | ---------------------- |
| `@angular/localize`                     | ❌                     |
| `ngx-translate` or `@jsverse/transloco` | ❌                     |
| Backend `AddJsonLocalization()`         | ✅ (Phase 2 done)      |
| Backend `UseRequestLocalization()`      | ✅ (Phase 2 done)      |
| Backend JSON resource files             | ✅ (Phase 2 done)      |
| `ApplicationUser.PreferredLanguage`     | ✅ (Phase 1 done)      |
| PrimeNG locale/translation config       | ❌                     |
| Angular dynamic `LOCALE_ID`             | ❌ (hardcoded `tr-TR`) |

---

## Phase 1 — Backend: User Language Preference

### Goal

Add `PreferredLanguage` field to `ApplicationUser` so user's language choice persists in the database.

### Changes

#### 1.1 — `ApplicationUser.cs` (Infrastructure/Identity)

```csharp
// Add new property
public string PreferredLanguage { get; set; } = "tr";
```

#### 1.2 — `ApplicationUserConfiguration.cs` (Infrastructure/Data/Configurations)

```csharp
builder.Property(u => u.PreferredLanguage)
    .HasMaxLength(10)
    .HasDefaultValue("tr");
```

#### 1.3 — `UserProfileDto.cs` (Application/Users/Common)

```csharp
public string PreferredLanguage { get; init; } = "tr";
```

#### 1.4 — `UpdateUserProfileCommand.cs` (Application/Users/UpdateProfile)

```csharp
// Add PreferredLanguage parameter
public record UpdateUserProfileCommand(
    string FirstName, string LastName, string? PhoneNumber, string Email, string PreferredLanguage
) : ICommand;
```

#### 1.5 — `UpdateUserProfileCommandValidator.cs`

```csharp
private static readonly string[] SupportedLanguages = ["tr", "en", "de"];

RuleFor(x => x.PreferredLanguage)
    .NotEmpty()
    .Must(lang => SupportedLanguages.Contains(lang))
    .WithMessage("Supported languages: tr, en, de");
```

#### 1.6 — `IUserManager.cs` (Application/Common/Interfaces)

Update `UpdateUserProfileAsync` signature to include `preferredLanguage` parameter.

#### 1.7 — `UserManagerService.cs` (Infrastructure/Identity)

Update implementation to persist `PreferredLanguage`.

#### 1.8 — EF Core Migration

```bash
# From backend/Api
dotnet ef migrations add AddPreferredLanguage --project ../Infrastructure
dotnet ef database update --project ../Infrastructure
```

### Validation

- `dotnet build` passes
- New migration created
- Profile GET returns `preferredLanguage`
- Profile PUT accepts and persists `preferredLanguage`

---

## Phase 2 — Backend: Server-Side Localization Infrastructure

### Goal

Set up .NET localization middleware so that every request's `Accept-Language` header determines the response language.

### Changes

#### 2.1 — Resource Files Structure

Create marker class and JSON resource files in `Application/`:

```
Application/
├── Common/
│   └── Localization/
│       └── SharedErrors.cs              ← Marker class (empty)
├── Resources/
│   └── Common/
│       └── Localization/
│           ├── SharedErrors.en.json     ← English (fallback)
│           ├── SharedErrors.tr.json     ← Turkish
│           └── SharedErrors.de.json     ← German
```

> **⚠️ JSON Convention**: Each language gets a `{Marker}.{culture}.json` file. The `en` file is the fallback — if a user requests an unsupported culture (e.g., `fr`), the middleware falls back to `en` (via `SetDefaultCulture("en")`).
>
> **NuGet Package Required**: Add `My.Extensions.Localization.Json` to `Application.csproj`:
>
> ```bash
> cd backend
> dotnet add Application/Application.csproj package My.Extensions.Localization.Json
> ```
>
> This package is [officially referenced by Microsoft Learn](https://learn.microsoft.com/aspnet/core/fundamentals/localization-extensibility?view=aspnetcore-10.0#localization-resources) as the JSON alternative to `.resx`. It implements `IStringLocalizer` with flat JSON key-value files instead of XML.

**Why Application layer?** Domain can't have `IStringLocalizer` dependency. Application already defines DTOs and business logic. Infrastructure registers the services.

#### 2.2 — Marker Class: `SharedErrors.cs`

```csharp
namespace KuyumSmart.Application.Common.Localization;

// Marker class — IStringLocalizer<SharedErrors> uses this type to locate
// Application/Resources/Common/Localization/SharedErrors.{culture}.json
#pragma warning disable S2094
public class SharedErrors;
#pragma warning restore S2094
```

#### 2.3 — Resource File Content Pattern

**`SharedErrors.en.json`** (English — fallback):

```json
{
  "Product.GetById.NotFound": "Product not found.",
  "Product.NotFound": "Product with ID {0} was not found.",
  "User.Register.EmailAlreadyExists": "A user with this email address already exists."
}
```

**`SharedErrors.tr.json`** (Turkish):

```json
{
  "Product.GetById.NotFound": "Ürün bulunamadı.",
  "Product.NotFound": "{0} numaralı ürün bulunamadı.",
  "User.Register.EmailAlreadyExists": "Bu e-posta adresiyle zaten bir kullanıcı mevcut."
}
```

**`SharedErrors.de.json`** (German):

```json
{
  "Product.GetById.NotFound": "Produkt nicht gefunden.",
  "Product.NotFound": "Produkt mit ID {0} wurde nicht gefunden.",
  "User.Register.EmailAlreadyExists": "Ein Benutzer mit dieser E-Mail-Adresse existiert bereits."
}
```

> **Parametrized errors**: Use `string.Format` placeholders `{0}`, `{1}` instead of C# string interpolation. (Details in Phase 3.)

#### 2.4 — Application DI: `DependencyInjection.cs`

```csharp
using My.Extensions.Localization.Json;

// JSON localization — replaces .resx with flat JSON key-value files
services.AddJsonLocalization(options => options.ResourcesPath = ["Resources"]);
```

> **⚠️ CRITICAL**: `ResourcesPath = ["Resources"]` is REQUIRED. Note that `My.Extensions.Localization.Json` uses `string[]` (not `string` like the built-in `AddLocalization`). Without it, the localizer looks for JSON files next to the marker class (`Common/Localization/`), not in the `Resources/` subfolder. Since our file structure places JSON files at `Application/Resources/Common/Localization/`, this option MUST be set.

#### 2.5 — `Program.cs` Middleware Configuration

```csharp
// After builder.Services...
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    string[] supported = ["tr", "en", "de"];
    options.SetDefaultCulture("en")                    // Unknown language → English
        .AddSupportedCultures(supported)
        .AddSupportedUICultures(supported);
    options.RequestCultureProviders =
    [
        new AcceptLanguageHeaderRequestCultureProvider()
    ];
});

// In middleware pipeline (BEFORE UseSecurity, BEFORE MapEndpoints):
app.UseRequestLocalization();
```

> **Default = English**: If `Accept-Language` header is missing or unsupported (e.g., `ja`), response will be in English. This is the SaaS standard — English is the universal fallback.

### How It Works

```
Client sends: Accept-Language: de
→ RequestLocalizationMiddleware sets CultureInfo.CurrentUICulture = "de"
→ IStringLocalizer<SharedErrors>["Product.NotFound"] → SharedErrors.de.json → German value
→ API response ProblemDetails.Detail = "Produkt nicht gefunden."
```

### Validation

- `dotnet build` passes
- `Accept-Language: en` → English error messages
- `Accept-Language: de` → German error messages
- `Accept-Language: tr` → Turkish error messages
- No `Accept-Language` header → English (default)
- `Accept-Language: ja` (unsupported) → English (fallback)

---

## Phase 3 — Backend: Domain Error Localization

### Goal

Make `Error.Description` in API responses dynamically localized without changing the Domain layer's error definitions.

### Key Design Constraint

Domain layer cannot depend on `IStringLocalizer` (Clean Architecture — no external dependencies). Error localization happens at the **API boundary**.

### Changes

#### 3.1 — Extend `Error` Record for Parameterized Errors

**`Error.cs`** (Domain/Common):

```csharp
public record Error
{
    // ... existing properties

    /// <summary>
    /// Parameters for string.Format interpolation in localized messages.
    /// Null for static errors, populated for parameterized errors.
    /// </summary>
    public object[]? Parameters { get; init; }

    // New factory overloads for parameterized errors:
    public static Error Failure(string code, string description, params object[] parameters)
        => new(code, description, ErrorType.Failure) { Parameters = parameters };
    public static Error NotFound(string code, string description, params object[] parameters)
        => new(code, description, ErrorType.NotFound) { Parameters = parameters };
    // ... same for all other factory methods
}
```

#### 3.2 — Refactor Parameterized Domain Errors

**Before** (current — string interpolation, unlocalizable):

```csharp
public static Error NotFound(int id) =>
    Error.NotFound("Product.NotFound", $"{id} numaralı ürün bulunamadı.");
```

**After** (parameterized — localizable):

```csharp
public static Error NotFound(int id) =>
    Error.NotFound("Product.NotFound", "Product with ID {0} was not found.", id);
```

> **Note**: `Description` becomes an **English developer-facing fallback**. The localized version comes from JSON resource files at the API boundary. All error descriptions (including static readonly ones) should be in English to match the English fallback JSON convention. This ensures that if localization lookup fails, the user still sees a meaningful English message.

#### 3.3 — Complete Parameterized Error Inventory

These errors use string interpolation and need refactoring:

| File                       | Method                                                         | Parameters                    |
| -------------------------- | -------------------------------------------------------------- | ----------------------------- |
| **ProductErrors.cs**       |                                                                |                               |
|                            | `NotFound(int id)`                                             | `{0}` = id                    |
|                            | `CreateCodeAlreadyExists(string code)`                         | `{0}` = code                  |
|                            | `UpdateCodeAlreadyExists(string code)`                         | `{0}` = code                  |
|                            | `ImageNotFoundInRemaining(int imageId)`                        | `{0}` = imageId               |
|                            | `RestoreAlreadyPermanentlyDeleted(int id)`                     | `{0}` = id                    |
|                            | `RestoreNotInTrash(int id)`                                    | `{0}` = id                    |
|                            | `RestorePeriodExpired(int id)`                                 | `{0}` = id                    |
|                            | `PermanentDeleteAlreadyDeleted(int id)`                        | `{0}` = id                    |
|                            | `PermanentDeleteNotInTrash(int id)`                            | `{0}` = id                    |
|                            | `ImageDeletionPartialFailure(int failedCount, int totalCount)` | `{0}` = failed, `{1}` = total |
| **UserErrors.cs**          |                                                                |                               |
|                            | `NotFoundWithId(int userId)`                                   | `{0}` = userId                |
|                            | `RoleAssignmentFailed(int userId)` (if exists)                 | `{0}` = userId                |
| **SubscriptionErrors.cs**  |                                                                |                               |
|                            | `BillingCycleAlreadySet(BillingCycle)`                         | `{0}` = billingCycle          |
|                            | `UserLimitReached(int current, int max)`                       | `{0}` = current, `{1}` = max  |
|                            | `StoreLimitReached(int current, int max)`                      | `{0}` = current, `{1}` = max  |
|                            | `ProductLimitReached(int current, int max)`                    | `{0}` = current, `{1}` = max  |
| **ImpersonationErrors.cs** |                                                                |                               |
|                            | `TargetUserNotFound(int targetUserId)`                         | `{0}` = targetUserId          |

#### 3.4 — Localized Error Resolution at API Boundary

**`IErrorLocalizer.cs`** (Application/Common/Interfaces):

```csharp
namespace KuyumSmart.Application.Common.Interfaces;

public interface IErrorLocalizer
{
    /// <summary>
    /// Looks up the localized message for the given error using Error.Code as resource key.
    /// Falls back to Error.Description if no resource is found.
    /// Applies string.Format with Error.Parameters if present.
    /// </summary>
    string Localize(Error error);
}
```

**`ErrorLocalizer.cs`** (Infrastructure/Localization):

```csharp
namespace KuyumSmart.Infrastructure.Localization;

public class ErrorLocalizer(IStringLocalizer<SharedErrors> localizer) : IErrorLocalizer
{
    public string Localize(Error error)
    {
        var localized = localizer[error.Code];
        var template = localized.ResourceNotFound ? error.Description : localized.Value;

        return error.Parameters is { Length: > 0 }
            ? string.Format(template, error.Parameters)
            : template;
    }
}
```

**Register in Infrastructure DI**:

```csharp
services.AddScoped<IErrorLocalizer, ErrorLocalizer>();
```

#### 3.5 — Update `CustomResults.cs` to Use `IErrorLocalizer`

**Problem**: `CustomResults` is currently static. It needs access to `IErrorLocalizer`.

**Option A**: Add `HttpContext` parameter to `CustomResults.Problem()` and resolve from `RequestServices`.  
**Option B** (Preferred — minimal endpoint changes): Create a `Result` extension method in `Api/Extensions/ResultExtensions.cs`.

**⚠️ Why Option B?** Option A requires changing ALL ~42 endpoint handler signatures to add `HttpContext httpContext` parameter and changing every `CustomResults.Problem` call to a lambda `r => CustomResults.Problem(r, httpContext)`. Option B adds a single extension method and uses it as a drop-in replacement in `Match()` calls e.g. `result.Match(Results.Ok, result.ToLocalizedProblem(httpContext))`.

```csharp
// Api/Extensions/ResultExtensions.cs
public static class ResultExtensions
{
    /// <summary>
    /// Converts a failed Result to a localized ProblemDetails response.
    /// Resolves IErrorLocalizer from HttpContext.RequestServices.
    /// </summary>
    public static IResult ToLocalizedProblem(this Result result, HttpContext httpContext)
    {
        if (result.IsSuccess) throw new InvalidOperationException();

        var localizer = httpContext.RequestServices.GetRequiredService<IErrorLocalizer>();

        return Results.Problem(
            title: result.Error.Code,
            detail: localizer.Localize(result.Error),
            statusCode: GetStatusCode(result.Error.Type),
            extensions: GetLocalizedErrors(result, localizer)
        );
    }

    // Keep existing Match/Problem overloads for backwards compatibility
}
```

**⚠️ Migration Strategy**: Rather than updating all 42 endpoints at once, you can:

1. Add the new `ToLocalizedProblem` extension method
2. Keep the old `CustomResults.Problem` working (unlocalized fallback)
3. Migrate endpoints incrementally, feature by feature
4. Use a simple find-and-replace pattern: `CustomResults.Problem` → `r => r.ToLocalizedProblem(httpContext)`

````

#### 3.6 — Update Endpoint Match Calls

**Before**:
```csharp
return result.Match(
    onSuccess: product => TypedResults.Ok(product),
    onFailure: CustomResults.Problem
);
````

**After**:

```csharp
static async Task<IResult> GetProduct(int id, IMediator mediator, HttpContext httpContext)
{
    var result = await mediator.Send(new GetProductQuery(id));
    return result.Match(
        onSuccess: product => TypedResults.Ok(product),
        onFailure: r => r.ToLocalizedProblem(httpContext)
    );
}
```

> **⚠️ Note**: `HttpContext httpContext` is added as a parameter to the endpoint handler method. Minimal API injects it automatically. The `ToLocalizedProblem` extension method handles the localization internally.
>
> **Scope of change**: ~42 endpoint handler methods across `Products.cs`, `Stores.cs`, `Users.cs`, `Subscriptions.cs`, `Reports.cs`, `TenantCategorySettings.cs`, and `Admin/*.cs`. Prefer incremental migration over big-bang.

### Resource File Content — Complete Error Inventory

All ~107 error codes from 9 domain error files must be added to the 3 JSON files (`tr`, `en`, `de`).

See [Phase 3 Appendix: Error Code Directory](#phase-3-appendix-error-code-directory) for the complete list.

### Validation

- `dotnet build` passes
- Static errors (readonly) — localized via `Error.Code` lookup
- Parameterized errors — `string.Format` with `Parameters` array
- Unknown error codes — fall back to `Error.Description`
- All endpoint handlers updated to pass `HttpContext`

---

## Phase 4 — Backend: FluentValidation Localization

### Goal

FluentValidation messages automatically render in the correct language based on the request's `Accept-Language` header.

### How It Works

`UseRequestLocalization()` middleware sets `CultureInfo.CurrentUICulture` per request. FluentValidation reads `CurrentUICulture` automatically. **No changes to `ValidationBehaviour.cs` needed.**

### Changes

#### 4.1 — Built-in Validators (Generic Messages)

FluentValidation **already includes** Turkish, English, and German translations for built-in validators (`NotEmpty`, `MaximumLength`, `EmailAddress`, etc.). They activate automatically when `CurrentUICulture` is set.

**Action**: Remove ALL custom `.WithMessage()` calls that duplicate built-in messages:

**Before** (25 validator files, ~85 custom Turkish messages):

```csharp
RuleFor(x => x.Name)
    .NotEmpty().WithMessage("Mağaza adı gereklidir.")
    .MaximumLength(200).WithMessage("Mağaza adı 200 karakterden uzun olamaz.");
```

**After** (built-in messages handle this):

```csharp
RuleFor(x => x.Name)
    .NotEmpty()
    .MaximumLength(200);
```

> FluentValidation will automatically produce:
>
> - TR: `"'Name' boş olmamalı."` / `"'Name' uzunluğu en fazla 200 karakter olmalı."`
> - EN: `"'Name' must not be empty."` / `"'Name' must be 200 characters or fewer."`
> - DE: `"'Name' darf nicht leer sein."` / `"'Name' muss kürzer als oder gleich 200 Zeichen lang sein."`

#### 4.2 — Custom Business Validation Messages

For validators with **business-specific** `.WithMessage()` (not matching any built-in validator), use `IStringLocalizer`:

**Example — `CreateProductCommandValidator.cs`**:

```csharp
public class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator(IStringLocalizer<SharedErrors> localizer)
    {
        RuleFor(x => x.Price)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Price.MustBePositive"]);
    }
}
```

#### 4.3 — Validator Files Requiring Changes

| File                                    | Current `.WithMessage()` Count | Action                                                  |
| --------------------------------------- | ------------------------------ | ------------------------------------------------------- |
| `RegisterUserCommandValidator.cs`       | ~8 Turkish                     | Remove built-in duplicates, IStringLocalizer for custom |
| `CreateProductCommandValidator.cs`      | ~6 Turkish                     | Remove built-in duplicates                              |
| `UpdateProductCommandValidator.cs`      | ~6 Turkish                     | Remove built-in duplicates                              |
| `CreateStoreCommandValidator.cs`        | ~4 Turkish                     | Remove built-in duplicates                              |
| `UpdateStoreCommandValidator.cs`        | ~4 Turkish                     | Remove built-in duplicates                              |
| `CreateSubscriptionCommandValidator.cs` | ~5 Turkish                     | Remove built-in, IStringLocalizer for business          |
| `RecordPaymentCommandValidator.cs`      | ~4 Turkish                     | Remove built-in, IStringLocalizer for business          |
| `CreateUserCommandValidator.cs`         | ~4 mixed                       | Remove built-in duplicates                              |
| `UpdateUserCommandValidator.cs`         | ~3 English                     | Already correct English defaults                        |
| `UpdateUserProfileCommandValidator.cs`  | 0                              | Add language validation                                 |
| `ResetUserPasswordCommandValidator.cs`  | ~2 English                     | Already correct                                         |
| ~14 others                              | ~39 total                      | Audit and remove duplicates                             |

#### 4.4 — `{PropertyName}` Display Names

FluentValidation uses `{PropertyName}` placeholder which defaults to the C# property name (e.g., `FirstName`). For user-facing messages, override with `.WithName()` using the **`Func<T, string>` overload** for lazy evaluation:

```csharp
RuleFor(x => x.FirstName)
    .NotEmpty()
    .WithName(_ => localizer["PropertyName.FirstName"]);   // "Ad" / "First Name" / "Vorname"
```

> **⚠️ Why `Func` overload?** `WithName(localizer["..."])` evaluates the localizer at validator construction time. While validators are `Transient` by default (new instance per request, so culture IS correct), using the `Func` overload `WithName(_ => localizer["..."])` is defensive: it still works correctly even if validator lifetime is changed to `Singleton` for performance in the future.

**Add property name resources**:

```json
// SharedErrors.tr.json
{
  "PropertyName.FirstName": "Ad",
  "PropertyName.LastName": "Soyad",
  "PropertyName.Email": "E-posta",
  "PropertyName.Price": "Fiyat"
}
```

### Validation

- `dotnet build` passes
- `Accept-Language: en` → English validation messages
- `Accept-Language: tr` → Turkish validation messages
- `Accept-Language: de` → German validation messages
- Built-in validators auto-translate
- Custom business messages come from JSON resource files

---

## Phase 5 — Backend: Identity Error Localization

### Goal

Replace `TurkishIdentityErrorDescriber` with a localized describer that works for all supported languages.

### Changes

#### 5.1 — Create Resource Files

```
Application/Resources/Common/Localization/
├── IdentityErrors.en.json       ← English (fallback)
├── IdentityErrors.tr.json       ← Turkish
└── IdentityErrors.de.json       ← German
```

> **Same convention as SharedErrors**: each language gets `{Marker}.{culture}.json`. English is the fallback.

**Marker class**: `Application/Common/Localization/IdentityErrors.cs`

#### 5.2 — `LocalizedIdentityErrorDescriber.cs` (Infrastructure/Identity)

Replaces `TurkishIdentityErrorDescriber`:

```csharp
public class LocalizedIdentityErrorDescriber(
    IStringLocalizer<IdentityErrors> localizer
) : IdentityErrorDescriber
{
    public override IdentityError DuplicateEmail(string email) => new()
    {
        Code = nameof(DuplicateEmail),
        Description = string.Format(localizer["Identity.DuplicateEmail"], email),
    };

    public override IdentityError PasswordTooShort(int length) => new()
    {
        Code = nameof(PasswordTooShort),
        Description = string.Format(localizer["Identity.PasswordTooShort"], length),
    };

    // ... all 20 overrides
}
```

#### 5.3 — Resource Content (20 Identity errors, 3 languages)

**English (`IdentityErrors.en.json` — fallback)**:

```json
{
  "Identity.DuplicateEmail": "Email '{0}' is already taken.",
  "Identity.PasswordTooShort": "Password must be at least {0} characters."
}
```

**Turkish (`IdentityErrors.tr.json`)**:

```json
{
  "Identity.DuplicateEmail": "'{0}' e-posta adresi zaten kullanılıyor.",
  "Identity.PasswordTooShort": "Şifre en az {0} karakter olmalıdır."
}
```

**German (`IdentityErrors.de.json`)**:

```json
{
  "Identity.DuplicateEmail": "Die E-Mail-Adresse '{0}' wird bereits verwendet.",
  "Identity.PasswordTooShort": "Das Passwort muss mindestens {0} Zeichen lang sein."
}
```

#### 5.4 — DI Registration Update

```csharp
// In AddIdentityServices() — on the IdentityBuilder chain:
// Remove: .AddErrorDescriber<TurkishIdentityErrorDescriber>()
// Add:    .AddErrorDescriber<LocalizedIdentityErrorDescriber>()
```

> **⚠️ CRITICAL**: The existing code uses `.AddErrorDescriber<T>()` chained on `IdentityBuilder`, NOT `services.AddScoped<>()`. Using `AddScoped<IdentityErrorDescriber, LocalizedIdentityErrorDescriber>()` will NOT work because Identity uses its own DI registration via `AddErrorDescriber<T>()`. Always use the builder pattern.

#### 5.5 — Delete `TurkishIdentityErrorDescriber.cs`

### Validation

- `dotnet build` passes
- Register with duplicate email:
  - `Accept-Language: tr` → `"'test@test.com' e-posta adresi zaten kullanılıyor."`
  - `Accept-Language: en` → `"Email 'test@test.com' is already taken."`
  - `Accept-Language: de` → `"Die E-Mail-Adresse 'test@test.com' wird bereits verwendet."`

---

## Phase 6 — Frontend: Transloco Setup & Language Service

### Goal

Install and configure `@jsverse/transloco` for runtime language switching in Angular 21.

### Changes

#### 6.1 — Install Package

```bash
cd angular
npm install @jsverse/transloco
```

#### 6.2 — Translation Files

```
angular/src/assets/i18n/
├── tr.json      ← Turkish
├── en.json      ← English
└── de.json      ← German
```

**JSON structure** (nested, feature-based):

```json
{
  "common": {
    "save": "Kaydet",
    "cancel": "Vazgeç",
    "confirm": "Onayla",
    "delete": "Sil",
    "edit": "Düzenle",
    "create": "Oluştur",
    "loading": "Yükleniyor...",
    "yes": "Evet",
    "no": "Hayır",
    "close": "Kapat",
    "search": "Ara...",
    "noData": "Veri bulunamadı.",
    "success": "Başarılı",
    "error": "Hata",
    "info": "Bilgi",
    "warning": "Uyarı"
  },
  "auth": {
    "login": "Giriş",
    "register": "Kayıt",
    "logout": "Çıkış Yap",
    "email": "E-posta",
    "password": "Şifre",
    "forgotPassword": "Şifremi unuttum"
  },
  "nav": {
    "home": "Ana Sayfa",
    "products": "Ürünler",
    "management": "Yönetim",
    "stores": "Mağazalar",
    "reports": "Raporlar",
    "categoryMargins": "Kategori Kar Marjları",
    "subscription": "Abonelik Bilgileri",
    "userManagement": "Kullanıcı Yönetimi",
    "platformManagement": "Platform Yönetimi",
    "dashboard": "Dashboard",
    "tenantManagement": "Tenant Yönetimi",
    "shortcodeUtility": "ShortCode Utility",
    "cacheManagement": "Önbellek Yönetimi"
  },
  "profile": { ... },
  "products": { ... },
  "stores": { ... },
  "subscription": { ... },
  "validation": {
    "required": "{label} zorunludur.",
    "email": "Lütfen geçerli bir e-posta adresi girin.",
    "minlength": "En az {requiredLength} karakter olmalıdır.",
    "maxlength": "{requiredLength} karakterden fazla olamaz.",
    "pattern": "Geçersiz format.",
    "min": "Minimum değer {min} olmalıdır.",
    "max": "Maksimum değer {max} olmalıdır.",
    "mismatch": "{label} eşleşmiyor.",
    "passwordMismatch": "Şifreler eşleşmiyor.",
    "emailMismatch": "E-posta adresleri eşleşmiyor."
  },
  "confirm": {
    "deleteHeader": "Silme Onayı",
    "deleteMessage": "Bu kaydı silmek istediğinize emin misiniz? Bu işlem geri alınamaz.",
    "deleteSuccess": "Kayıt başarıyla silindi",
    "deleteAccept": "Sil",
    "removeHeader": "Kaldırma Onayı",
    "removeMessage": "Bu kaydı kaldırmak istediğinize emin misiniz?",
    "removeSuccess": "Kayıt başarıyla kaldırıldı",
    "removeAccept": "Kaldır",
    "updateHeader": "Güncelleme Onayı",
    "updateMessage": "Bu kaydı güncellemek istediğinize emin misiniz?",
    "updateSuccess": "Kayıt başarıyla güncellendi",
    "updateAccept": "Güncelle",
    "createHeader": "Oluşturma Onayı",
    "createMessage": "Bu kaydı oluşturmak istediğinize emin misiniz?",
    "createSuccess": "Kayıt başarıyla oluşturuldu",
    "createAccept": "Oluştur",
    "genericHeader": "Onay",
    "genericMessage": "İşleme devam etmek istediğinize emin misiniz?",
    "genericSuccess": "İşlem başarıyla tamamlandı",
    "genericAccept": "Onayla",
    "reject": "Vazgeç",
    "failure": "İşlem başarısız oldu. Lütfen tekrar deneyin."
  },
  "primeng": { ... }
}
```

#### 6.3 — `TranslocoHttpLoader` — `angular/src/app/core/i18n/transloco-http.loader.ts`

```typescript
import { HttpClient } from "@angular/common/http";
import { inject, Injectable } from "@angular/core";
import { Translation, TranslocoLoader } from "@jsverse/transloco";

@Injectable({ providedIn: "root" })
export class TranslocoHttpLoader implements TranslocoLoader {
  private readonly http = inject(HttpClient);

  getTranslation(lang: string) {
    return this.http.get<Translation>(`/assets/i18n/${lang}.json`);
  }
}
```

#### 6.4 — `app.config.ts` Changes

```typescript
import { provideTransloco } from '@jsverse/transloco';
import { TranslocoHttpLoader } from './core/i18n/transloco-http.loader';

// In providers array:
provideTransloco({
  config: {
    availableLangs: ['tr', 'en', 'de'],
    defaultLang: 'en',
    fallbackLang: 'en',
    reRenderOnLangChange: true,
    prodMode: environment.production,
    missingHandler: { useFallbackTranslation: true },
  },
  loader: TranslocoHttpLoader,
}),
```

> **⚠️ `defaultLang: 'en'`**: This is the language Transloco loads initially before `LanguageService.init()` runs. Since `init()` executes via `provideAppInitializer` (see below) and immediately calls `setActiveLang()` with the detected language, `defaultLang` only matters for the brief moment before init. Setting it to `'en'` (our universal fallback) is correct. A Polish user would momentarily load English, then switch to English anyway; a Turkish user would momentarily load English, then switch to Turkish via detection.
>
> **`fallbackLang: 'en'`**: If a translation key is missing in the active language (e.g., German), Transloco falls back to the English translation file.

````

Remove hardcoded `LOCALE_ID`:
```typescript
// Remove: { provide: LOCALE_ID, useValue: 'tr-TR' }
// Add dynamic LOCALE_ID (see Phase 7)
````

#### 6.4a — Register `LanguageService.init()` as App Initializer

```typescript
import { provideAppInitializer } from '@angular/core';
import { LanguageService } from './core/i18n/language.service';

// In providers array (BEFORE auth initializer!):
provideAppInitializer(() => inject(LanguageService).init()),
```

> **⚠️ Order matters**: `LanguageService.init()` MUST run BEFORE `AuthService.initialize()`. Language detection sets the UI language and `Accept-Language` header before any API calls. If auth initializer runs first, the profile fetch would use the wrong language header.

#### 6.5 — `LanguageService` — `angular/src/app/core/i18n/language.service.ts`

```typescript
import { Injectable, inject, signal, computed } from "@angular/core";
import { TranslocoService } from "@jsverse/transloco";

export type SupportedLang = "tr" | "en" | "de";
const SUPPORTED_LANGS: SupportedLang[] = ["tr", "en", "de"];
const STORAGE_KEY = "kuyumsmart-lang";

@Injectable({ providedIn: "root" })
export class LanguageService {
  private readonly transloco = inject(TranslocoService);

  readonly #currentLang = signal<SupportedLang>(this.getInitialLang());
  readonly currentLang = this.#currentLang.asReadonly();
  readonly currentLocale = computed<string>(() => {
    switch (this.#currentLang()) {
      case "tr":
        return "tr-TR";
      case "de":
        return "de-DE";
      default:
        return "en-US";
    }
  });

  /** Called during APP_INITIALIZER */
  init(): void {
    this.applyLang(this.#currentLang());
  }

  /** Called after login when UserProfileDto is available */
  syncFromProfile(preferredLang: string): void {
    const lang = this.normalize(preferredLang);
    if (lang !== this.#currentLang()) {
      this.setLanguage(lang);
    }
  }

  setLanguage(lang: SupportedLang): void {
    this.#currentLang.set(lang);
    localStorage.setItem(STORAGE_KEY, lang);
    this.applyLang(lang);
  }

  /** Detection: localStorage → navigator.language → 'en' */
  private getInitialLang(): SupportedLang {
    const stored = localStorage.getItem(STORAGE_KEY);
    if (stored && this.isSupported(stored)) return stored as SupportedLang;

    const browserLang = navigator.language.split("-")[0];
    if (this.isSupported(browserLang)) return browserLang as SupportedLang;

    return "en"; // Fallback for unsupported languages
  }

  private applyLang(lang: SupportedLang): void {
    this.transloco.setActiveLang(lang);
    document.documentElement.lang = lang;
    // PrimeNG locale & Angular locale handled in Phase 7
  }

  private normalize(lang: string): SupportedLang {
    const short = lang.split("-")[0].toLowerCase();
    return this.isSupported(short) ? (short as SupportedLang) : "en";
  }

  private isSupported(lang: string): boolean {
    return SUPPORTED_LANGS.includes(lang as SupportedLang);
  }
}
```

### Validation

- `npm run build` passes
- Transloco loads translation files
- `LanguageService.setLanguage('en')` switches UI to English
- Browser with `navigator.language = 'de'` → UI opens in German
- Browser with `navigator.language = 'ja'` → UI opens in English (fallback)

---

## Phase 7 — Frontend: Accept-Language Interceptor & PrimeNG Locale

### Goal

Every API request automatically includes the correct `Accept-Language` header. PrimeNG and Angular locale data switch dynamically.

### Changes

#### 7.1 — `LanguageInterceptor` — `angular/src/app/core/i18n/language.interceptor.ts`

```typescript
import { HttpInterceptorFn } from "@angular/common/http";
import { inject } from "@angular/core";
import { LanguageService } from "./language.service";

export const languageInterceptor: HttpInterceptorFn = (req, next) => {
  const lang = inject(LanguageService).currentLang();
  const cloned = req.clone({
    setHeaders: { "Accept-Language": lang },
  });
  return next(cloned);
};
```

#### 7.2 — Register in Interceptor Chain (`app.config.ts`)

```typescript
withInterceptors([
  credentialsInterceptor,
  languageInterceptor,        // ← NEW — before auth
  authInterceptor,
  loadingInterceptor,
  subscriptionStatusInterceptor,
  errorInterceptor,
]),
```

#### 7.3 — PrimeNG Locale — `angular/src/app/core/i18n/primeng-locale.ts`

```typescript
import { SupportedLang } from "./language.service";

export function getPrimeNGTranslation(lang: SupportedLang): Record<string, unknown> {
  return translations[lang];
}

const translations: Record<SupportedLang, Record<string, unknown>> = {
  tr: {
    accept: "Tamam",
    reject: "İptal",
    choose: "Seç",
    upload: "Yükle",
    cancel: "İptal",
    dayNames: ["Pazar", "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi"],
    dayNamesShort: ["Paz", "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt"],
    dayNamesMin: ["Pz", "Pt", "Sa", "Ça", "Pe", "Cu", "Ct"],
    monthNames: [
      "Ocak",
      "Şubat",
      "Mart",
      "Nisan",
      "Mayıs",
      "Haziran",
      "Temmuz",
      "Ağustos",
      "Eylül",
      "Ekim",
      "Kasım",
      "Aralık",
    ],
    monthNamesShort: ["Oca", "Şub", "Mar", "Nis", "May", "Haz", "Tem", "Ağu", "Eyl", "Eki", "Kas", "Ara"],
    today: "Bugün",
    clear: "Temizle",
    weekHeader: "Hf",
    firstDayOfWeek: 1,
    dateFormat: "dd.mm.yy",
    weak: "Zayıf",
    medium: "Orta",
    strong: "Güçlü",
    passwordPrompt: "Bir şifre girin",
    emptyMessage: "Sonuç bulunamadı",
    emptyFilterMessage: "Sonuç bulunamadı",
    // Paginator
    startsWith: "İle başlar",
    contains: "İçerir",
    notContains: "İçermez",
    endsWith: "İle biter",
    equals: "Eşittir",
    notEquals: "Eşit değil",
  },
  en: {
    accept: "OK",
    reject: "Cancel",
    choose: "Choose",
    upload: "Upload",
    cancel: "Cancel",
    dayNames: ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"],
    dayNamesShort: ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"],
    dayNamesMin: ["Su", "Mo", "Tu", "We", "Th", "Fr", "Sa"],
    monthNames: [
      "January",
      "February",
      "March",
      "April",
      "May",
      "June",
      "July",
      "August",
      "September",
      "October",
      "November",
      "December",
    ],
    monthNamesShort: ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"],
    today: "Today",
    clear: "Clear",
    weekHeader: "Wk",
    firstDayOfWeek: 0,
    dateFormat: "mm/dd/yy",
    weak: "Weak",
    medium: "Medium",
    strong: "Strong",
    passwordPrompt: "Enter a password",
    emptyMessage: "No results found",
    emptyFilterMessage: "No results found",
    startsWith: "Starts with",
    contains: "Contains",
    notContains: "Not contains",
    endsWith: "Ends with",
    equals: "Equals",
    notEquals: "Not equals",
  },
  de: {
    accept: "OK",
    reject: "Abbrechen",
    choose: "Wählen",
    upload: "Hochladen",
    cancel: "Abbrechen",
    dayNames: ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"],
    dayNamesShort: ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"],
    dayNamesMin: ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"],
    monthNames: [
      "Januar",
      "Februar",
      "März",
      "April",
      "Mai",
      "Juni",
      "Juli",
      "August",
      "September",
      "Oktober",
      "November",
      "Dezember",
    ],
    monthNamesShort: ["Jan", "Feb", "Mär", "Apr", "Mai", "Jun", "Jul", "Aug", "Sep", "Okt", "Nov", "Dez"],
    today: "Heute",
    clear: "Löschen",
    weekHeader: "KW",
    firstDayOfWeek: 1,
    dateFormat: "dd.mm.yy",
    weak: "Schwach",
    medium: "Mittel",
    strong: "Stark",
    passwordPrompt: "Geben Sie ein Passwort ein",
    emptyMessage: "Keine Ergebnisse gefunden",
    emptyFilterMessage: "Keine Ergebnisse gefunden",
    startsWith: "Beginnt mit",
    contains: "Enthält",
    notContains: "Enthält nicht",
    endsWith: "Endet mit",
    equals: "Gleich",
    notEquals: "Ungleich",
  },
};
```

#### 7.4 — Dynamic Angular Locale

**`app.config.ts`** — import all 3 locales and register them:

```typescript
import localeTr from "@angular/common/locales/tr";
import localeEn from "@angular/common/locales/en";
import localeDe from "@angular/common/locales/de";

registerLocaleData(localeTr, "tr-TR");
registerLocaleData(localeEn, "en-US");
registerLocaleData(localeDe, "de-DE");
```

**⚠️ `LOCALE_ID` Limitation**: Angular's `LOCALE_ID` is a DI token evaluated **once** at bootstrap. A `useFactory` with `inject(LanguageService).currentLocale()` would call the signal once and freeze the value permanently. It does NOT update dynamically when language changes.

**Two approaches** (choose one):

**Approach A — Manual pipe parameters** (simpler, recommended for MVP):

```typescript
// Don't provide LOCALE_ID dynamically. Instead, pass locale to pipes explicitly:
// {{ price | currency:'TRY':'symbol':'1.2-2':currentLocale() }}
// {{ date | date:'dd.MM.yyyy':undefined:currentLocale() }}
```

**Approach B — Force re-bootstrap** (heavier, for full SPA experience):

```typescript
// Store the initial locale from LanguageService, provide it statically.
// When user changes language, persist to localStorage and do location.reload().
// On reload, LanguageService.getInitialLang() reads localStorage → correct LOCALE_ID.
{  provide: LOCALE_ID,
   useFactory: () => {
     const lang = inject(LanguageService);
     return lang.currentLocale();  // Evaluated once at bootstrap — correct if page was just reloaded
   }
}
```

> **Recommendation**: Use **Approach A** for MVP. Most date/number formatting in KuyumSmart uses PrimeNG components (DatePicker, InputNumber) which have their own locale system (Phase 7.3). Only a few `date` and `currency` pipes need explicit locale parameters.

````

#### 7.5 — Integrate PrimeNG Locale into `LanguageService.applyLang()`

```typescript
import { PrimeNG } from 'primeng/config';

@Injectable({ providedIn: 'root' })
export class LanguageService {
  private readonly transloco = inject(TranslocoService);
  private readonly primeNG = inject(PrimeNG);  // ← Field injection, NOT inside method

  // ... other fields ...

  private applyLang(lang: SupportedLang): void {
    this.transloco.setActiveLang(lang);
    document.documentElement.lang = lang;

    // PrimeNG locale
    this.primeNG.setTranslation(getPrimeNGTranslation(lang));
  }
}
````

> **⚠️ CRITICAL**: `inject()` MUST be called at the field/constructor level, NOT inside a method body. Calling `inject(PrimeNG)` inside `applyLang()` would throw `NG0203: inject() must be called from an injection context`. Store the reference as a class field using `private readonly primeNG = inject(PrimeNG);`.

### Validation

- `npm run build` passes
- All API requests include `Accept-Language` header matching current UI language
- PrimeNG datepicker shows correct month/day names per language
- PrimeNG paginator shows "rows per page" text in correct language
- `date` pipe formats dates according to current locale (dd.MM.yyyy for TR, MM/dd/yyyy for EN)

---

## Phase 8 — Frontend: Core & Shared Component Translation ✅

> **Status**: Completed  
> **Branch**: `localization`

### Goal

Translate all core services, shared components, utility functions, and their callers using the `injectT()` factory function pattern.

### Architecture Decision: `injectT()` Pattern

After evaluating four approaches (`*transloco` directive, `TranslocoPipe`, direct `inject(TranslocoService)`, and `injectT()` factory), the team unanimously chose the **`injectT()` factory function** pattern for all Phase 8+ translations:

**Why `injectT()`?**

- No wrapper `<div *transloco="let t">` elements polluting templates
- No pipe overhead or change detection concerns
- Single `protected readonly t = injectT()` per component — clean injection
- Signal-reactive: uses `toSignal(transloco.langChanges$)` internally so templates auto-update on language change
- `TranslateFn` type exported for pure function parameters — keeps functions testable

**Pattern Rules:**

| Context | Pattern | Example |
|---------|---------|---------|
| Components | `protected readonly t = injectT()` | `{{ t('key') }}` in template, `this.t('key')` in TS |
| Services/Stores | `readonly #t = injectT()` | `this.#t('key')` |
| Pure functions | Accept `t: TranslateFn` as 1st param | `getLabel(t, value)` → `t('key')` |
| Static option arrays | Convert to `computed()` signals | `stateOptions = computed(() => getOptions(this.t))` |

**Exception:** `TranslocoTitleStrategy` uses `inject(TranslocoService)` directly because `TitleStrategy.updateTitle()` runs outside component context (imperative, not template-reactive). This is documented with JSDoc in the source file.

### Infrastructure Created

#### `core/i18n/inject-t.ts`

```typescript
import { inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { TranslocoService } from '@jsverse/transloco';

/** Synchronous translation function returned by `injectT()`. */
export type TranslateFn = (key: string, params?: Record<string, unknown>) => string;

/**
 * Factory that returns a signal-reactive translate function.
 * Must be called in an injection context (constructor, field initializer, inject()).
 *
 * Reading `lang()` inside the returned closure during template evaluation
 * establishes a signal dependency → the template re-renders on language change.
 */
export function injectT(): TranslateFn {
  const transloco = inject(TranslocoService);
  const lang = toSignal(transloco.langChanges$);
  return (key: string, params?: Record<string, unknown>): string => {
    lang(); // signal dependency for reactivity
    return transloco.translate(key, params ?? {});
  };
}
```

#### `core/i18n/index.ts`

```typescript
export { injectT } from './inject-t';
export type { TranslateFn } from './inject-t';
```

### Changes

#### 8.1 — `confirm-dialog.helper.ts` (~20 strings)

```typescript
// Before: private readonly transloco = inject(TranslocoService);
// After:  readonly #t = injectT();

// Before: header: 'Silme Onayı'
// After:  header: this.#t('confirm.deleteHeader')
```

#### 8.2 — `toast.helper.ts` (4 strings)

```typescript
// Before: summary ?? 'Başarılı'
// After:  summary ?? this.#t('common.success')
```

#### 8.3 — `validation.helper.ts` (~10 strings)

```typescript
readonly #t = injectT();

// Before: required: '{label} zorunludur.'
// After:  required: this.#t('validation.required', { label })
```

> **Note**: `ValidationHelper` calls `this.#t()` inside methods, so translations are always current — no `computed()` needed.

#### 8.4 — `menu-items.ts` (~12 labels + ~12 descriptions)

Pure function accepts `TranslateFn` as parameter:

```typescript
export function getMenuItems(
  session: SessionStore,
  subscription: SubscriptionStore,
  t: TranslateFn,
): NavMenuItem[] {
  return [
    { label: t('nav.home'), icon: 'pi pi-home', routerLink: '/home', key: 'home' },
    { label: t('nav.products'), icon: 'pi pi-tag', routerLink: '/products', key: 'products' },
    // ...
  ];
}
```

> `NavMenuItem` gained an optional `key?: string` field for stable identity tracking (instead of tracking by label, which changes with language).

#### 8.5 — `app-shell.ts` / `app-shell.html` (~5 strings)

```typescript
protected readonly t = injectT();

// User menu items, impersonation banner, footer logout — all use this.t('key')
// Menu items tracked by item.key (stable) instead of item.label (changes with language)
// userMenuItems converted to computed() signal for reactivity
```

#### 8.6 — `api-error-handler-service.ts` (~4 strings)

```typescript
readonly #t = injectT();

// Before: 'Bu işlem için yetkiniz yok.'
// After:  this.#t('errors.forbidden')
```

> **Note**: Most error messages come from backend already localized. Frontend only needs translations for generic fallback messages and subscription-specific UI messages.

#### 8.7 — `subscription.store.ts` (~15 strings)

```typescript
readonly #t = injectT();
// Subscription banner messages, warning texts — all use this.#t('key')
```

#### 8.8 — `subscription.utils.ts` (~30 labels across 6 functions)

All 6 utility functions accept `t: TranslateFn` as their first parameter:

```typescript
import type { TranslateFn } from '@core/i18n';

export function getSubscriptionStatusDisplay(t: TranslateFn, status: SubscriptionStatus) {
  switch (status) {
    case 'Active':   return { label: t('subscription.status.active'),   severity: 'success' as const };
    // ...
  }
}

// Same pattern for: getSubscriptionPlanDisplay, getAccessLevelDisplay,
// getBillingCycleLabel, getPaymentMethodLabel, getDaysUntilExpiryDisplay
```

#### 8.9 — `product-helpers.ts` (5 state labels)

Separated concerns — severity config (no translation) vs. label keys (translation needed):

```typescript
import type { TranslateFn } from '@core/i18n';

const PRODUCT_STATE_SEVERITY: Record<ProductState, string> = { /* no translation */ };
const PRODUCT_STATE_KEY: Record<ProductState, string> = {
  Draft: 'products.state.draft',
  Active: 'products.state.active',
  // ...
};

export function getProductStateLabel(t: TranslateFn, state: ProductState): string {
  return t(PRODUCT_STATE_KEY[state] ?? 'products.state.unknown');
}

// PRODUCT_STATE_OPTIONS constant → getProductStateOptions(t) function
export function getProductStateOptions(t: TranslateFn) { /* ... */ }
```

#### 8.10 — `transloco-title.strategy.ts` (Route titles)

```typescript
// Uses inject(TranslocoService) directly — documented exception
// TitleStrategy.updateTitle() is imperative, not signal-reactive
@Injectable()
export class TranslocoTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);
  private readonly transloco = inject(TranslocoService);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    const titleKey = this.buildTitle(snapshot);
    if (titleKey) {
      this.title.setTitle(`${this.transloco.translate(`routes.${titleKey}`)} | KuyumSmart`);
    }
  }
}
```

Registered in `app.config.ts`:
```typescript
{ provide: TitleStrategy, useClass: TranslocoTitleStrategy }
```

Route definitions use keys instead of hardcoded strings:
```typescript
// Before: title: 'Giriş'
// After:  title: 'login'     (resolved as: routes.login → "Giriş" / "Login" / "Anmeldung")
```

#### 8.11 — `app.html` (3 global dialog button strings)

```html
<!-- Before: acceptLabel="Tamam" -->
<!-- After:  [acceptLabel]="t('common.ok')" -->
```

#### 8.12 — Shared Components

| Component         | Strings                                   | Action                           |
| ----------------- | ----------------------------------------- | -------------------------------- |
| `page-header`     | Receives via `@Input` — no hardcoded text | Callers pass translated values   |
| `dialog-header`   | Receives via `@Input`                     | Callers pass translated values   |
| `usage-indicator` | ~5 strings ("Sınırsız", "Limit aşıldı!") | `injectT()`, `this.t()` in TS   |
| `chart-card`      | Receives via `@Input`                     | Callers pass translated values   |

#### 8.13 — Caller Updates (Cascading Changes)

Because utility functions (`subscription.utils.ts`, `product-helpers.ts`, `menu-items.ts`) gained a `t: TranslateFn` parameter, all callers were updated:

| File | Changes |
|------|---------|
| `payment.ts` | Added `injectT()`, passed `this.t` to 4 util calls |
| `subscription-view.ts` | Added `injectT()`, all util calls + `planOptions`/`billingCycleOptions`/`paymentMethods` → `computed()` |
| `product-list.ts` | Added `injectT()`, `stateOptions` → `computed()`, template `stateOptions()` |
| `product-form-dialog.ts` | Added `injectT()`, `stateOptions` → `computed()`, template `stateOptions()` |
| `dashboard.ts` | Added `injectT()`, passed `this.t` to all subscription util calls |
| `tenants.ts` | Added `injectT()`, `planOptions`/`statusOptions` → `computed()`, template `()` |
| `home.ts` | Added `injectT()`, passed `this.t` to `getMenuItems()` |

> **Key pattern**: Static option arrays that depend on translated labels MUST be converted to `computed()` signals so they re-evaluate when language changes. Template references go from `[options]="stateOptions"` to `[options]="stateOptions()"`.

### Validation

- ✅ `npm run build` passes (Angular 21.1.5)
- ✅ `dotnet build` passes (.NET 10)
- ✅ Confirm dialog shows correct language for header/message/buttons
- ✅ Toast summaries show "Success"/"Başarılı"/"Erfolgreich"
- ✅ Validation messages auto-switch language
- ✅ Navigation menu items switch language (tracked by stable `key`, not `label`)
- ✅ Browser tab titles switch language
- ✅ Subscription status/plan/billing labels switch language
- ✅ Product state labels and filter options switch language
- ✅ 4-agent code review passed (Opus, Sonnet, Codex, Gemini) — zero issues

---

## Phase 9 — Frontend: Feature Component Translation

### Goal

Translate all 30 feature component templates and their TypeScript files.

### Component Inventory

| Feature Area                     | Components                                                                                                                                           | Estimated Strings |
| -------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------- | ----------------- |
| **Auth**                         | `login.html`, `register.html`, `auth-card.html`                                                                                                      | ~15               |
| **Home**                         | `home.html`                                                                                                                                          | ~15               |
| **Products**                     | `product-list.html`, `product-form-dialog.html`, `product-detail.html`, `product-trash.html`, `product-image-upload.html`, `product-image-card.html` | ~45               |
| **Stores**                       | `store-list.html`, `store-form-dialog.html`                                                                                                          | ~20               |
| **User Profile**                 | `user-profile.html`                                                                                                                                  | ~25               |
| **Admin/Reports**                | `reports.html`                                                                                                                                       | ~15               |
| **Admin/Subscription**           | `subscription-view.html`, `payment.html`, `usage-indicator.html`                                                                                     | ~20               |
| **Admin/TenantCategorySettings** | `tenant-category-settings.html`, `category-margin-edit-dialog.html`                                                                                  | ~10               |
| **Admin/UserManagement**         | `user-management.html`, `user-form-dialog.html`, `reset-password-dialog.html`                                                                        | ~20               |
| **Platform/Dashboard**           | `dashboard.html`, `currency-status-card.html`, `provider-currency-card.html`                                                                         | ~15               |
| **Platform/Tenants**             | `tenants.html`, `tenant-form-dialog.html`                                                                                                            | ~15               |
| **Platform/ShortcodeUtility**    | `shortcode-utility.html`                                                                                                                             | ~5                |
| **Platform/CacheManagement**     | `cache-management.html`                                                                                                                              | ~5                |
| **Landing**                      | `landing.html`                                                                                                                                       | ~30               |
| **Total**                        | **34 templates**                                                                                                                                     | **~255**          |

### Translation Pattern for Templates

**Using `injectT()` factory function** (established in Phase 8):

```typescript
import { injectT } from '@core/i18n';

@Component({
  // No TranslocoDirective import needed!
  imports: [/* other imports */],
  // ...
})
export class MyComponent {
  protected readonly t = injectT();
}
```

```html
<!-- Before -->
<p-button label="Kaydet" icon="pi pi-check"></p-button>

<!-- After — no wrapper elements needed -->
<p-button [label]="t('common.save')" icon="pi pi-check"></p-button>
```

**For TypeScript files** — use `this.t()` directly:

```typescript
protected readonly t = injectT();

// In methods:
this.messageHelper.success(this.t('products.createSuccess'));
```

**For pure functions** — accept `TranslateFn` parameter:

```typescript
import type { TranslateFn } from '@core/i18n';

export function getLabel(t: TranslateFn, value: string): string {
  return t(`namespace.${value}`);
}

// Caller:
const label = getLabel(this.t, someValue);
```

**For option arrays / static data** — use `computed()` signals:

```typescript
stateOptions = computed(() => getOptions(this.t));
// Template: [options]="stateOptions()"
```

### Feature Translation JSON Structure

```json
{
  "products": {
    "title": "Ürünler",
    "subtitle": "Ürünlerinizi görüntüleyin, ekleyin ve düzenleyin",
    "createButton": "Yeni Ürün",
    "columns": {
      "image": "Resim",
      "code": "Ürün Kodu",
      "name": "Ürün Adı",
      "category": "Kategori",
      "store": "Mağaza",
      "state": "Durum",
      "price": "Fiyat",
      "weight": "Ağırlık",
      "actions": "İşlemler"
    },
    "form": {
      "title": "Ürün Bilgileri",
      "name": "Ürün Adı",
      "code": "Ürün Kodu",
      "description": "Açıklama",
      "price": "Fiyat",
      "weight": "Ağırlık (gr)"
    },
    "state": {
      "draft": "Taslak",
      "active": "Aktif",
      "archived": "Arşivlendi",
      "deleted": "Silindi",
      "unknown": "Bilinmiyor"
    },
    "detail": { ... },
    "trash": { ... },
    "createSuccess": "Ürün başarıyla oluşturuldu",
    "updateSuccess": "Ürün başarıyla güncellendi",
    "deleteSuccess": "Ürün başarıyla silindi"
  },
  "stores": { ... },
  "admin": { ... },
  "platform": { ... },
  "landing": { ... }
}
```

### Validation

- `npm run build` passes
- Every visible string in the UI changes when language is switched
- No hardcoded Turkish text remains
- PrimeNG table column headers, empty messages — all translated
- Form labels, placeholders, validation messages — all translated

---

## Phase 10 — Frontend: Profile Language Selector & Login Page Selector

### Goal

Users can change their language from the profile page (persisted) and from the login/register page (for pre-auth language selection).

### Changes

#### 10.1 — Profile Page Language Selector

In `user-profile.html` — add a language section:

```html
<div class="field">
  <label>{{ t('profile.language') }}</label>
  <p-select
    [options]="languageOptions"
    [(ngModel)]="selectedLanguage"
    (onChange)="onLanguageChange($event.value)"
    optionLabel="label"
    optionValue="value"
  >
    <ng-template let-item pTemplate="selectedItem">
      <span>{{ item.flag }} {{ item.label }}</span>
    </ng-template>
    <ng-template let-item pTemplate="item">
      <span>{{ item.flag }} {{ item.label }}</span>
    </ng-template>
  </p-select>
</div>
```

**Language options** (labels always in their native language — never translated):

```typescript
readonly languageOptions = [
  { label: 'Türkçe', value: 'tr', flag: '🇹🇷' },
  { label: 'English', value: 'en', flag: '🇺🇸' },
  { label: 'Deutsch', value: 'de', flag: '🇩🇪' },
];
```

**On change**:

1. `LanguageService.setLanguage(lang)` → immediate UI switch
2. Update `UpdateUserProfileCommand` with new `preferredLanguage` → backend persistence
3. `localStorage` updated automatically

#### 10.2 — Login/Register Page Mini Language Selector

In `app-shell.html` or a global component, add a minimal language selector visible on public pages:

```html
<!-- Small language selector in top-right corner of login/register pages -->
<div class="language-selector">
  <p-select
    [options]="languageOptions"
    [ngModel]="currentLang()"
    (onChange)="switchLanguage($event.value)"
    optionLabel="flag"
    optionValue="value"
    class="w-16"
  />
</div>
```

This allows users to switch language **before logging in**. The choice persists in `localStorage`.

#### 10.3 — Auth Flow Integration

In `AuthService.fetchCurrentUserProfile()`:

```typescript
// ⚠️ LanguageService must be injected as a CLASS FIELD, not inside tap()!
private readonly languageService = inject(LanguageService);

// Inside fetchCurrentUserProfile():
tap(profile => {
  this.sessionStore.setUser(profile);
  this.sessionStore.setRoles(profile.roles ?? []);
  // Sync language from profile
  this.languageService.syncFromProfile(profile.preferredLanguage);
}),
```

> **⚠️ CRITICAL**: `inject(LanguageService)` CANNOT be called inside the `tap()` callback. RxJS operator callbacks run outside Angular's injection context, causing `NG0203: inject() must be called from an injection context`. The `LanguageService` reference must be stored as a class field using `private readonly languageService = inject(LanguageService);` and then used as `this.languageService` inside `tap()`.

### Validation

- Profile page shows language dropdown with flags
- Changing language on profile page → UI switches instantly + backend saves
- Login page shows mini language selector
- After login, profile's `PreferredLanguage` overrides current UI language if different
- `localStorage` always reflects current language

---

## Phase 11 — NSwag Regeneration & Integration Testing

### Goal

Regenerate TypeScript API client after backend changes and verify end-to-end.

### Steps

1. **Run backend**: `dotnet run` from `backend/Api/`
2. **Regenerate client**: `npm run nswag` from `angular/` (separate terminal!)
3. **Verify generated code**: `UpdateUserProfileCommand` now includes `preferredLanguage`
4. **Fix frontend callers**: Update all `updateProfile()` calls to include `preferredLanguage`

### Build Verification

```bash
# Terminal 1 — Backend
cd backend/Api
dotnet build

# Terminal 2 — Frontend
cd angular
npm run build
```

Both must pass with zero errors.

### Integration Test Matrix

| Test Case                                  | Accept-Language  | Expected                                                 |
| ------------------------------------------ | ---------------- | -------------------------------------------------------- |
| Domain error: Product not found            | `tr`             | `"Ürün bulunamadı."`                                     |
| Domain error: Product not found            | `en`             | `"Product not found."`                                   |
| Domain error: Product not found            | `de`             | `"Produkt nicht gefunden."`                              |
| Parameterized: Product with ID 5 not found | `en`             | `"Product with ID 5 was not found."`                     |
| Validation: Empty name                     | `tr`             | `"'Name' boş olmamalı."`                                 |
| Validation: Empty name                     | `en`             | `"'Name' must not be empty."`                            |
| Identity: Duplicate email                  | `de`             | `"Die E-Mail-Adresse 'x@y.com' wird bereits verwendet."` |
| No header                                  | (none)           | English (default)                                        |
| Unsupported: `ja`                          | `ja`             | English (fallback)                                       |
| UI: Menu items                             | User selects DE  | All menu items in German                                 |
| UI: Confirm dialog                         | User selects EN  | "Delete Confirmation", "Are you sure..."                 |
| UI: PrimeNG datepicker                     | User selects DE  | "Januar", "Februar", etc.                                |
| UI: Date pipe                              | User selects EN  | "02/27/2026" format                                      |
| UI: Date pipe                              | User selects TR  | "27.02.2026" format                                      |
| Profile save                               | Set lang to `de` | Persisted in DB, reload shows German                     |
| First visit (browser DE)                   | Auto-detect      | UI opens in German                                       |
| First visit (browser JA)                   | Auto-detect      | UI opens in English (fallback)                           |

---

## Important Design Decisions & Constraints

### A. Database Content is NOT Translated

**This i18n implementation covers UI text and system messages only.** The following database content remains in the language the user entered it:

- Product names, descriptions, codes
- Store names, addresses
- User-entered notes, comments
- Category names (tenant-defined)

**Rationale**: KuyumSmart is a B2B tool where store owners enter their own product data. Translating user-generated content would require a completely different architecture (per-language columns or a translation table). This is out of scope for MVP.

**Impact**: A German user browsing a Turkish store's products will see Turkish product names with a German UI. This is expected and acceptable for a B2B tool.

### B. Currency & Number Formatting vs. UI Language

**CRITICAL for a jewelry application**: Currency and number formatting must be **independent** of UI language in certain contexts.

| Context                             | Format Rule                           | Example                           |
| ----------------------------------- | ------------------------------------- | --------------------------------- |
| **Prices displayed to store owner** | Always TRY with Turkish number format | `1.234,56 ₺`                      |
| **Prices in reports**               | TRY with locale-appropriate format    | TR: `1.234,56 ₺`, EN: `₺1,234.56` |
| **Weight (gram)**                   | Locale-appropriate decimal separator  | TR: `3,75 gr`, EN: `3.75 gr`      |
| **Generic numbers**                 | Follow UI language locale             | TR: `1.234`, EN: `1,234`          |

**Implementation approach**:

- Use PrimeNG `InputNumber` component's `locale` property for form inputs
- Use Angular `CurrencyPipe` with explicit locale parameter for display: `{{ price | currency:'TRY':'symbol':'1.2-2':currentLocale() }}`
- **Never** rely solely on `LOCALE_ID` for currency formatting — pass locale explicitly

> **Why?** A German-speaking user (`de-DE` locale) managing a Turkish jewelry store expects prices in TRY (Turkish Lira), not EUR. The currency is TRY regardless of UI language. Only the number format may change (decimal separator, thousand separator).

### C. Pluralization

For MVP, **pluralization is deferred**. Turkish and German have simpler plural rules than some languages, and the current string inventory doesn't have many plural-dependent messages.

**If needed later**, install `@jsverse/transloco-messageformat`:

```bash
npm install @jsverse/transloco-messageformat messageformat
```

```typescript
// In app.config.ts:
import { provideTranslocoMessageformat } from '@jsverse/transloco-messageformat';

// Add to providers:
provideTranslocoMessageformat(),
```

```json
// In translation JSON:
{
  "products.count": "{count, plural, =0 {No products} one {1 product} other {{count} products}}"
}
```

> **Deferral rationale**: Adding MessageFormat increases bundle size and complexity. Current UI uses patterns like "X / Y" for limits and simple counts. Pluralization can be added incrementally without breaking existing translations.

### D. Translation Management Workflow

| Question                              | Answer                                                                                                                                                |
| ------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Who writes Turkish translations?**  | Developer (native speaker) + product owner review                                                                                                     |
| **Who writes English translations?**  | Developer + AI assistance + native speaker review                                                                                                     |
| **Who writes German translations?**   | AI-generated draft + native German speaker review                                                                                                     |
| **Where are translations stored?**    | Backend: JSON files in `Application/Resources/`. Frontend: JSON files in `angular/src/assets/i18n/`                                                   |
| **How to add a new language?**        | 1) Add `{Marker}.{lang}.json` files, 2) Add `{lang}.json`, 3) Add to `SUPPORTED_LANGS` array, 4) Add PrimeNG translations, 5) Add Angular locale data |
| **How to find missing translations?** | Transloco's `missingHandler` logs warnings in dev mode. JSON localizer falls back to English file.                                                    |

**Translation file format conventions**:

- Backend JSON: Use `Error.Code` as key, message as value. Parameters use `{0}`, `{1}` placeholders.
- Frontend JSON: Nested by feature (`products.title`, `confirm.deleteHeader`). Parameters use named placeholders (`{label}`, `{count}`).

---

## Language Detection Flow

```
┌─────────────────────────────────┐
│         User Opens App          │
└────────────┬────────────────────┘
             │
             ▼
┌─────────────────────────────────┐
│  Check localStorage('lang')    │
│  Found?                        │
│  ├─ YES → Use stored language  │
│  └─ NO  → Check browser lang   │
│           navigator.language    │
│           Supported?            │
│           ├─ YES → Use it      │
│           └─ NO  → Use 'en'   │
└────────────┬────────────────────┘
             │
             ▼
┌─────────────────────────────────┐
│  APP_INITIALIZER runs          │
│  LanguageService.init()        │
│  - Set Transloco active lang   │
│  - Set <html lang="xx">       │
│  - Set PrimeNG translation    │
│  - Set Angular locale         │
└────────────┬────────────────────┘
             │
             ▼
┌─────────────────────────────────┐
│  AuthService.initialize()      │
│  Cookie valid?                 │
│  ├─ YES → Fetch profile        │
│  │  profile.preferredLanguage  │
│  │  Different from current?    │
│  │  ├─ YES → Switch to profile│
│  │  │  lang + update storage  │
│  │  └─ NO  → Keep current     │
│  └─ NO  → Stay unauthenticated│
│           (keep detected lang) │
└────────────┬────────────────────┘
             │
             ▼
┌─────────────────────────────────┐
│  User changes lang in Profile  │
│  1. UI switches instantly      │
│  2. localStorage updated       │
│  3. Backend profile updated    │
│  4. Future API calls use       │
│     Accept-Language: {lang}    │
└─────────────────────────────────┘
```

---

## File Inventory

### New Files to Create

| Path                                                               | Purpose                                |
| ------------------------------------------------------------------ | -------------------------------------- |
| **Backend**                                                        |                                        |
| `Application/Common/Localization/SharedErrors.cs`                  | Marker class for IStringLocalizer      |
| `Application/Common/Localization/IdentityErrors.cs`                | Marker class for Identity errors       |
| `Application/Resources/Common/Localization/SharedErrors.en.json`   | English translations (fallback)        |
| `Application/Resources/Common/Localization/SharedErrors.tr.json`   | Turkish translations                   |
| `Application/Resources/Common/Localization/SharedErrors.de.json`   | German translations                    |
| `Application/Resources/Common/Localization/IdentityErrors.en.json` | English Identity errors (fallback)     |
| `Application/Resources/Common/Localization/IdentityErrors.tr.json` | Turkish Identity errors                |
| `Application/Resources/Common/Localization/IdentityErrors.de.json` | German Identity errors                 |
| `Application/Common/Interfaces/IErrorLocalizer.cs`                 | Interface for error localization       |
| `Infrastructure/Localization/ErrorLocalizer.cs`                    | IStringLocalizer-based implementation  |
| `Infrastructure/Identity/LocalizedIdentityErrorDescriber.cs`       | Replaces TurkishIdentityErrorDescriber |
| **Frontend**                                                       |                                        |
| `angular/src/assets/i18n/tr.json`                                  | Turkish UI translations                |
| `angular/src/assets/i18n/en.json`                                  | English UI translations                |
| `angular/src/assets/i18n/de.json`                                  | German UI translations                 |
| `angular/src/app/core/i18n/language.service.ts`                    | Language detection & switching         |
| `angular/src/app/core/i18n/language.interceptor.ts`                | Accept-Language HTTP interceptor       |
| `angular/src/app/core/i18n/transloco-http.loader.ts`               | Transloco file loader                  |
| `angular/src/app/core/i18n/primeng-locale.ts`                      | PrimeNG translation data (3 languages) |
| `angular/src/app/core/i18n/transloco-title.strategy.ts`            | Route title translation strategy       |

### Files to Modify

| Path                                                                   | Change                                                               |
| ---------------------------------------------------------------------- | -------------------------------------------------------------------- |
| **Backend**                                                            |                                                                      |
| `Application/Application.csproj`                                       | Add `My.Extensions.Localization.Json` NuGet package                  |
| `Domain/Common/Error.cs`                                               | Add `Parameters` property + factory overloads                        |
| `Domain/Products/ProductErrors.cs`                                     | Refactor parameterized errors                                        |
| `Domain/Users/UserErrors.cs`                                           | Refactor parameterized errors                                        |
| `Domain/Users/ImpersonationErrors.cs`                                  | Refactor parameterized errors                                        |
| `Domain/Subscriptions/SubscriptionErrors.cs`                           | Refactor parameterized errors                                        |
| `Domain/Stores/StoreErrors.cs`                                         | Review for parameterized errors                                      |
| `Infrastructure/Identity/ApplicationUser.cs`                           | Add `PreferredLanguage` property                                     |
| `Infrastructure/Data/Configurations/ApplicationUserConfiguration.cs`   | Configure `PreferredLanguage`                                        |
| `Infrastructure/Identity/UserManagerService.cs`                        | Handle `PreferredLanguage` in update                                 |
| `Infrastructure/DependencyInjection.cs`                                | Register localization services                                       |
| `Application/Users/Common/UserProfileDto.cs`                           | Add `PreferredLanguage`                                              |
| `Application/Users/UpdateProfile/UpdateUserProfileCommand.cs`          | Add `PreferredLanguage` parameter                                    |
| `Application/Users/UpdateProfile/UpdateUserProfileCommandValidator.cs` | Add language validation                                              |
| `Application/Common/Interfaces/IUserManager.cs`                        | Update `UpdateUserProfileAsync` signature                            |
| `Application/DependencyInjection.cs`                                   | Add `AddJsonLocalization()`                                          |
| `Api/Program.cs`                                                       | Add `UseRequestLocalization()` middleware                            |
| `Api/Common/CustomResults.cs`                                          | Add localized `Problem()` overload                                   |
| `Api/Endpoints/*.cs`                                                   | Pass `HttpContext` to `CustomResults.Problem()`                      |
| ~25 `*Validator.cs` files                                              | Remove duplicate `.WithMessage()`, add `IStringLocalizer` for custom |
| **Frontend**                                                           |                                                                      |
| `angular/package.json`                                                 | Add `@jsverse/transloco`                                             |
| `angular/src/app/app.config.ts`                                        | Add Transloco provider, dynamic LOCALE_ID, register locales          |
| `angular/src/app/app.html`                                             | Translate global dialog buttons                                      |
| `angular/src/app/app.routes.ts`                                        | Route titles → translation keys                                      |
| `angular/src/app/core/auth/auth.service.ts`                            | Sync language from profile                                           |
| `angular/src/app/core/layout/app-shell.ts`                             | Reactive menu items, translate labels                                |
| `angular/src/app/core/layout/app-shell.html`                           | Translate template strings                                           |
| `angular/src/app/core/layout/menu-items.ts`                            | Inject TranslocoService, translate labels                            |
| `angular/src/app/core/services/confirm-dialog.helper.ts`               | Inject Transloco, translate ~20 strings                              |
| `angular/src/app/core/services/toast.helper.ts`                        | Inject Transloco, translate 4 defaults                               |
| `angular/src/app/shared/components/field-errors/validation.helper.ts`  | Inject Transloco, translate ~10 messages                             |
| `angular/src/app/core/interceptors/error/api-error-handler-service.ts` | Translate fallback messages                                          |
| `angular/src/app/core/state/subscription.store.ts`                     | Translate ~15 strings                                                |
| `angular/src/app/features/admin/subscription/subscription.utils.ts`    | Translate ~15 labels                                                 |
| `angular/src/app/features/products/product-list/product-helpers.ts`    | Translate 5 state labels                                             |
| 37 HTML templates across features/, shared/, core/                     | `*transloco="let t"` + translate all text                            |
| ~15 TypeScript component files                                         | `inject(TranslocoService)` + translate TS strings                    |

### Files to Delete

| Path                                                       | Reason                                        |
| ---------------------------------------------------------- | --------------------------------------------- |
| `Infrastructure/Identity/TurkishIdentityErrorDescriber.cs` | Replaced by `LocalizedIdentityErrorDescriber` |

---

## Translation Key Convention

### Naming Pattern

```
{feature}.{context}.{element}
```

### Examples

| Key                     | Value (TR)          | Value (EN)           |
| ----------------------- | ------------------- | -------------------- |
| `common.save`           | Kaydet              | Save                 |
| `common.cancel`         | Vazgeç              | Cancel               |
| `nav.home`              | Ana Sayfa           | Home                 |
| `nav.products`          | Ürünler             | Products             |
| `products.title`        | Ürünler             | Products             |
| `products.columns.name` | Ürün Adı            | Product Name         |
| `products.state.active` | Aktif               | Active               |
| `confirm.deleteHeader`  | Silme Onayı         | Delete Confirmation  |
| `validation.required`   | {label} zorunludur. | {label} is required. |
| `routes.login`          | Giriş               | Login                |
| `profile.language`      | Dil                 | Language             |

### Backend Resource Key Pattern

Error codes (already exist, used as resource keys):

```
Product.GetById.NotFound        → "Product not found."
User.Register.EmailAlreadyExists → "A user with this email already exists."
Subscription.Limit.UsersReached → "User limit exceeded ({0}/{1})."
Identity.DuplicateEmail         → "Email '{0}' is already taken."
```

---

## Verification Checklist

### Backend

- [ ] `dotnet build` passes (zero errors)
- [ ] Migration created and applied
- [ ] Profile GET returns `preferredLanguage`
- [ ] Profile PUT accepts `preferredLanguage`
- [ ] `Accept-Language: en` → English error messages
- [ ] `Accept-Language: tr` → Turkish error messages
- [ ] `Accept-Language: de` → German error messages
- [ ] No `Accept-Language` → English (default)
- [ ] Unsupported language → English (fallback)
- [ ] Parameterized errors localized correctly
- [ ] FluentValidation auto-translates built-in rules
- [ ] Identity errors translate correctly
- [ ] All 25 validator files cleaned up

### Frontend

- [ ] `npm run build` passes (zero errors)
- [ ] `@jsverse/transloco` installed and configured
- [ ] 3 translation JSON files created (tr, en, de)
- [ ] `LanguageService` detects browser language
- [ ] `LanguageService` reads from localStorage
- [ ] `LanguageService` syncs from user profile
- [ ] `Accept-Language` interceptor works
- [ ] PrimeNG locale switches correctly
- [ ] Angular date/number pipes use correct locale
- [ ] All 37 templates translated
- [ ] All helper services translated
- [ ] Menu items reactive to language change
- [ ] Route titles translated
- [ ] Profile page has language selector
- [ ] Login page has mini language selector
- [ ] No hardcoded Turkish text remains anywhere
- [ ] NSwag client regenerated

### End-to-End

- [ ] Fresh user (no localStorage) → browser language detected
- [ ] Login → profile language overrides browser detection
- [ ] Language change in profile → immediate UI update + backend persist
- [ ] Page reload keeps current language (localStorage)
- [ ] API errors in correct language
- [ ] Validation errors in correct language
- [ ] PrimeNG components in correct language

---

## Estimated Effort

| Phase     | Effort           | Description                                                                                                   |
| --------- | ---------------- | ------------------------------------------------------------------------------------------------------------- |
| Phase 1   | 1-2 hours        | Backend: PreferredLanguage field + migration                                                                  |
| Phase 2   | 3-4 hours        | Backend: Localization infrastructure + NuGet + JSON setup + 107 error keys × 3 languages                      |
| Phase 3   | 5-7 hours        | Backend: Error record extension + ErrorLocalizer + CustomResults refactor + endpoint migration (~42 handlers) |
| Phase 4   | 3-4 hours        | Backend: 25 validator files audit, remove duplicate WithMessage, add IStringLocalizer for custom messages     |
| Phase 5   | 2-3 hours        | Backend: LocalizedIdentityErrorDescriber + 20 Identity errors × 3 languages                                   |
| Phase 6   | 2-3 hours        | Frontend: Transloco setup + LanguageService + TranslocoHttpLoader                                             |
| Phase 7   | 2-3 hours        | Frontend: Interceptor + PrimeNG locale + Angular locale + LOCALE_ID strategy                                  |
| Phase 8   | 4-6 hours ✅     | Frontend: Core/shared translation (~80 strings) + helpers + menu + routes — **COMPLETED** with `injectT()` pattern |
| Phase 9   | 8-12 hours       | Frontend: 34 templates (~255 strings) + 3 JSON translation files (TR/EN/DE)                                   |
| Phase 10  | 2-3 hours        | Frontend: Profile language selector + login selector + auth flow integration                                  |
| Phase 11  | 2-3 hours        | NSwag regeneration + integration testing + bug fixes                                                          |
| **Total** | **~34-50 hours** | **Realistic estimate including testing and debugging**                                                        |

> **Note**: The original estimate (24-36h) was optimistic. This revised estimate accounts for: writing 107+ error keys × 3 languages in JSON files, migrating 42 endpoint handlers, auditing 25 validator files, creating 3 complete JSON translation files (~400 keys each), and the inevitable debugging of edge cases (locale fallback, PrimeNG integration, auth flow timing).

---

_Last Updated: 2026-02-27_
