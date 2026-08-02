# Internationalization (i18n) Guide — TR / EN / DE

> **Last Updated**: 2026-04-01  
> **Languages**: Turkish (`tr-TR`), English (`en-US`), German (`de-DE`)  
> **Fallback Language**: English (`en-US`)

---

## Table of Contents

1. [Overview](#1-overview)
2. [Architecture: Hybrid Localization](#2-architecture-hybrid-localization)
3. [Backend Localization](#3-backend-localization)
   - [Request Culture Pipeline](#31-request-culture-pipeline)
   - [ILocalizer Interface](#32-ilocalizer-interface)
   - [JSON Resource Files](#33-json-resource-files)
   - [Domain Error Localization](#34-domain-error-localization)
   - [FluentValidation Localization](#35-fluentvalidation-localization)
   - [Identity Error Localization](#36-identity-error-localization)
   - [API Error Responses (CustomResults)](#37-api-error-responses-customresults)
4. [Frontend Localization](#4-frontend-localization)
   - [Transloco Configuration](#41-transloco-configuration)
   - [LanguageService](#42-languageservice)
   - [The `injectT()` Pattern](#43-the-injectt-pattern)
   - [Accept-Language Interceptor](#44-accept-language-interceptor)
   - [PrimeNG Locale](#45-primeng-locale)
   - [Angular Locale & Formatting Pipes](#46-angular-locale--formatting-pipes)
   - [Route Titles (TranslocoTitleStrategy)](#47-route-titles-translocotitlestrategy)
   - [Translation JSON Files](#48-translation-json-files)
5. [Language Detection Flow](#5-language-detection-flow)
6. [How To: Common Tasks](#6-how-to-common-tasks)
   - [Add a New Translation Key](#61-add-a-new-translation-key)
   - [Add a New Domain Error](#62-add-a-new-domain-error)
   - [Add a New Validator with Localized Messages](#63-add-a-new-validator-with-localized-messages)
   - [Add a New Language](#64-add-a-new-language)
   - [Translate a New Component](#65-translate-a-new-component)
7. [Design Decisions & Constraints](#7-design-decisions--constraints)
8. [File Reference](#8-file-reference)
9. [Future Considerations](#9-future-considerations)

---

## 1. Overview

KuyumSmart supports three languages — **Turkish**, **English**, and **German** — using a **hybrid localization** architecture:

| Layer        | Responsibility                                           | Technology                                                          |
| ------------ | -------------------------------------------------------- | ------------------------------------------------------------------- |
| **Backend**  | Error messages, validation messages, identity errors     | JSON resource files + `IStringLocalizer` + `Accept-Language` header |
| **Frontend** | UI text (labels, buttons, menus, placeholders, tooltips) | `@jsverse/transloco` v8 + static JSON files                         |

The backend uses [`My.Extensions.Localization.Json`](https://github.com/hishamco/My.Extensions.Localization.Json) — [officially referenced by Microsoft Learn](https://learn.microsoft.com/aspnet/core/fundamentals/localization-extensibility?view=aspnetcore-10.0#localization-resources) — for JSON-based `IStringLocalizer` support instead of `.resx`.

**Scope**: UI text and system messages only. Database content (product names, store names, user-entered data) is **not** translated — see [Design Decisions](#7-design-decisions--constraints).

**Special case**: Product categories are localized server-side via `ILocalizer` in `GetCategoriesQuery`. The cache key includes the current culture so each language gets its own cached copy. The frontend `LookupDataService` reloads categories when Transloco's active language changes.

---

## 2. Architecture: Hybrid Localization

### Why Hybrid (Not Client-Only)?

| Scenario               | Client-Only Approach                   | Hybrid (Current)                     |
| ---------------------- | -------------------------------------- | ------------------------------------ |
| Angular web app        | Must translate error codes client-side | Backend response already localized   |
| Mobile app (future)    | Must duplicate 200+ error translations | Gets localized errors from API       |
| 3rd-party API consumer | Gets raw English codes only            | Gets localized via `Accept-Language` |
| New error added        | Must update ALL clients                | Update backend JSON only             |

### Responsibility Matrix

| What                            | Who Localizes | Mechanism                                         |
| ------------------------------- | ------------- | ------------------------------------------------- |
| Domain error messages           | **Backend**   | `ILocalizer` + `AppTranslations.*.json`           |
| FluentValidation messages       | **Backend**   | `ILocalizer` for `.WithMessage()` / `.WithName()` |
| ASP.NET Core Identity errors    | **Backend**   | `LocalizedIdentityErrorDescriber` + JSON          |
| UI labels, buttons, menus       | **Frontend**  | Transloco `injectT()` + JSON files                |
| PrimeNG component labels        | **Frontend**  | `PrimeNG.setTranslation()` API                    |
| Date/number/currency formatting | **Frontend**  | Angular `LOCALE_ID` + `registerLocaleData`        |
| Route titles (browser tab)      | **Frontend**  | `TranslocoTitleStrategy`                          |

---

## 3. Backend Localization

### 3.1 Request Culture Pipeline

Configured in `Program.cs`:

```csharp
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    string[] supported = [LanguageCodes.Turkish, LanguageCodes.English, LanguageCodes.German];
    options.SetDefaultCulture(LanguageCodes.Default)
           .AddSupportedCultures(supported)
           .AddSupportedUICultures(supported);
    options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
});
```

Middleware position (before authentication, after CORS):

```csharp
app.UseRequestLocalization();  // Sets CultureInfo.CurrentUICulture from Accept-Language header
```

**Behavior**:

- `Accept-Language: tr-TR` → Turkish responses
- `Accept-Language: de-DE` → German responses
- `Accept-Language: ja` (unsupported) → English (default fallback)
- No header → English

### 3.2 ILocalizer Interface

**File**: `Application/Common/Interfaces/Localization/ILocalizer.cs`

The unified localization interface used across the Application and Infrastructure layers:

```csharp
public interface ILocalizer
{
    /// Looks up Error.Code in AppTranslations. Falls back to Error.DeveloperMessage.
    /// Applies string.Format with Error.Parameters when present.
    string this[Error error] { get; }

    /// Looks up key in AppTranslations. Falls back to the provided fallback string.
    string this[string key, string fallback] { get; }

    /// Looks up key in AppTranslations. Returns the key itself if not found.
    string this[string key] { get; }

    /// Looks up key, then formats with positional {0}, {1}, … arguments.
    string Format(string key, params ReadOnlySpan<object?> args);
}
```

**Implementation**: `Infrastructure/Localization/Localizer.cs` — wraps `IStringLocalizer<AppTranslations>`. Registered as a **singleton** in `LocalizationServiceExtensions.cs`.

**Path resolution**: `IStringLocalizer<AppTranslations>` resolves the marker class namespace `KuyumSmart.Infrastructure.Localization.AppTranslations` → strips assembly prefix → `Localization/AppTranslations` → prepends `ResourcesPath` → `Resources/Localization/AppTranslations.{culture}.json`, resolved relative to `Api/` (the startup project's `ContentRootPath`).

### 3.3 JSON Resource Files

**Location**: `Api/Resources/Localization/`

| File                      | Language           |
| ------------------------- | ------------------ |
| `AppTranslations.en.json` | English (fallback) |
| `AppTranslations.tr.json` | Turkish            |
| `AppTranslations.de.json` | German             |

**Structure** — flat key-value pairs using `Error.Code` as the key:

```json
{
  "Product.GetById.NotFound": "Product not found.",
  "Product.NotFound": "Product with ID {0} was not found.",
  "User.Register.EmailAlreadyExists": "A user with this email address already exists.",
  "Identity.DuplicateEmail": "Email '{0}' is already taken.",
  "PropertyName.Code": "Product Code",
  "PropertyName.Purity": "Purity",
  "Validation.Purity.Invalid": "Invalid purity value."
}
```

Parameters use `{0}`, `{1}`, … placeholders (standard `string.Format` syntax).

### 3.4 Domain Error Localization

Domain errors are defined as `static readonly` fields in `*Errors.cs` files (e.g., `ProductErrors.cs`). The `DeveloperMessage` is an **English-only** developer-facing fallback. Localized user-facing messages live in `AppTranslations.*.json`, keyed by `Error.Code`.

```csharp
// ✅ Correct — English DeveloperMessage, Code used as JSON resource key
public static readonly Error NotFound = Error.NotFound(
    "Product.GetById.NotFound", "Product not found.");

// ✅ Parameterized error — {0} is substituted at runtime
public static Error NotFound(int id) => Error.NotFound(
    "Product.NotFound", "Product with ID {0} was not found.", id);
```

The `Error` record carries an `object[]? Parameters` property. `FormatMessage(string template)` applies `string.Format` with `Parameters` safely (catches `FormatException`).

**Resolution flow**:

1. Handler returns `Result.Failure(ProductErrors.NotFound)`
2. Endpoint calls `result.Match(Results.Ok, CustomResults.Problem)`
3. `CustomResults` calls `_localizer[error]`
4. `Localizer` looks up `error.Code` in `AppTranslations.{culture}.json`
5. If found → returns localized message (with `FormatMessage` for parameters)
6. If not found → falls back to `error.DeveloperMessage` (English)

> **Rule**: Domain `DeveloperMessage` must always be in **English**. Turkish/German translations belong exclusively in `AppTranslations.tr.json` / `AppTranslations.de.json`. Never put non-English strings in domain error definitions.

### 3.5 FluentValidation Localization

Validators inject `ILocalizer` for custom messages and property display names:

```csharp
public class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator(IOptions<ImageOptions> imageOptions, ILocalizer localizer)
    {
        RuleFor(x => x.Code)
            .NotEmpty()
            .MaximumLength(20)
            .WithName(localizer["PropertyName.Code"]);

        RuleFor(x => x.Purity)
            .NotNull()
            .IsInEnum()
            .WithMessage(localizer["Validation.Purity.Invalid"])
            .WithName(localizer["PropertyName.Purity"]);
    }
}
```

**Key patterns**:

| Scenario                                           | Approach                                                                                                 |
| -------------------------------------------------- | -------------------------------------------------------------------------------------------------------- |
| Built-in rules (`NotEmpty`, `MaximumLength`, etc.) | FluentValidation has built-in translations for Turkish, English, and German. No `.WithMessage()` needed. |
| Property display names                             | `.WithName(localizer["PropertyName.X"])` → replaces `{PropertyName}` placeholder in messages             |
| Custom business messages                           | `.WithMessage(localizer["Validation.X.Y"])` → looked up from `AppTranslations.*.json`                    |

FluentValidation reads `CultureInfo.CurrentUICulture` (set by the `RequestLocalization` middleware) to select built-in translations automatically.

The `ValidationBehaviour<TRequest, TResponse>` MediatR pipeline behavior collects `FluentValidation.ValidationFailure` objects and converts them into a `ValidationError` result — no localization-specific logic needed at this layer.

### 3.6 Identity Error Localization

**File**: `Infrastructure/Identity/LocalizedIdentityErrorDescriber.cs`

Overrides all standard `IdentityErrorDescriber` methods using `IStringLocalizer<AppTranslations>`:

```csharp
public sealed class LocalizedIdentityErrorDescriber(
    IStringLocalizer<AppTranslations> localizer
) : IdentityErrorDescriber
{
    public override IdentityError DuplicateEmail(string email) => new()
    {
        Code = nameof(DuplicateEmail),
        Description = localizer["Identity.DuplicateEmail", email],
    };

    public override IdentityError PasswordTooShort(int length) => new()
    {
        Code = nameof(PasswordTooShort),
        Description = localizer["Identity.PasswordTooShort", length],
    };
    // ... all 22 standard methods covered
}
```

Registered via the Identity builder chain:

```csharp
.AddErrorDescriber<LocalizedIdentityErrorDescriber>()
```

> **Note**: Must use `.AddErrorDescriber<T>()` on the `IdentityBuilder`, not `services.AddScoped<>()`.

> All 22 overridable `IdentityErrorDescriber` methods are covered, including password rules, user/role duplicates, lockout, tokens, and recovery codes.

### 3.7 API Error Responses (CustomResults)

**File**: `Api/Common/CustomResults.cs`

`CustomResults` is configured once at startup with a static `ILocalizer` reference:

```csharp
// Program.cs
CustomResults.Configure(app.Services.GetRequiredService<ILocalizer>());
```

Endpoint handlers use it as a simple method group reference:

```csharp
static async Task<IResult> GetProduct(int id, IMediator mediator)
{
    var result = await mediator.Send(new GetProductQuery(id));
    return result.Match(
        onSuccess: product => TypedResults.Ok(product),
        onFailure: CustomResults.Problem
    );
}
```

`CustomResults.Problem()` builds a standard `ProblemDetails` response (RFC 9457 compliant):

- **`title`**: Human-readable English category label derived from `ErrorType` (e.g., `"Not Found"`, `"Conflict"`) — hardcoded in `GetTitle()`, **not** looked up from translation files
- **`detail`**: Localized error-specific message via `_localizer[error]` (falls back to `DeveloperMessage`)
- **`status`**: HTTP status code mapped from `ErrorType` (400/404/409/401/403/500/503)
- **`code`**: The machine-readable `Error.Code` (e.g., `"Product.Get.NotFound"`) — top-level extension, use this for control-flow decisions in the frontend
- **`errors`**: For `Error.FieldValidation()` only — standard `HttpValidationProblemDetails` dictionary keyed by field name (emitted via `Results.ValidationProblem`, which also includes the `code` extension)

---

## 4. Frontend Localization

### 4.1 Transloco Configuration

**Package**: `@jsverse/transloco` v8.2.1

Configured in `app.config.ts`:

```typescript
provideTransloco({
  config: {
    availableLangs: ["tr-TR", "en-US", "de-DE"],
    defaultLang: "en-US",
    fallbackLang: "en-US",
    reRenderOnLangChange: true,
    prodMode: !isDevMode(),
    missingHandler: { useFallbackTranslation: false },
  },
  loader: TranslocoHttpLoader,
});
```

`TranslocoHttpLoader` loads static JSON files from `/assets/i18n/{lang}.json`:

```typescript
@Injectable({ providedIn: "root" })
export class TranslocoHttpLoader implements TranslocoLoader {
  private readonly http = inject(HttpClient);

  getTranslation(lang: string): Observable<Translation> {
    return this.http.get<Translation>(`/assets/i18n/${lang}.json`);
  }
}
```

**Locale identifiers**: The project uses **BCP 47** tags throughout the active codebase — `tr-TR`, `en-US`, `de-DE` — not short codes. This aligns with Angular's `LOCALE_ID`, the backend's `LanguageCodes`, and the `Accept-Language` header.

> **Note**: `core/constants/language-codes.ts` exports ISO 639-1 short codes (`tr`, `en`, `de`). This file is a legacy artifact — it is not imported by any active code. The canonical language types are `SupportedLang` in `LanguageService` (BCP 47).

### 4.2 LanguageService

**File**: `core/i18n/language.service.ts`

Central service managing the active UI language as a **signal**:

```typescript
export type SupportedLang = "tr-TR" | "en-US" | "de-DE";

@Injectable({ providedIn: "root" })
export class LanguageService {
  readonly currentLang: Signal<SupportedLang>; // readonly signal

  init(): Observable<void>; // Called via provideAppInitializer
  setLanguage(lang: SupportedLang): void; // Persists + page reload
  syncFromProfile(preferredLang: string | null | undefined): void;
}
```

**Key behaviors**:

| Method              | What it does                                                                                                       |
| ------------------- | ------------------------------------------------------------------------------------------------------------------ |
| `init()`            | Loads translation file for the detected language. Returns `Observable<void>` so Angular waits before first render. |
| `setLanguage()`     | Saves to `localStorage` (`ks_lang`) and **reloads the page** (required for `LOCALE_ID` to update).                 |
| `syncFromProfile()` | Called after login. If the user's backend `preferredLanguage` differs from current, triggers `setLanguage()`.      |

**Language detection order** (on first load):

1. `localStorage` key `ks_lang`
2. `navigator.language` (browser language)
3. Fallback to `en-US`

Browser language normalization: first two characters → `tr` = `tr-TR`, `de` = `de-DE`, anything else = `en-US`.

**Side effects of `applyLang()`**:

- Sets Transloco active language → `injectT()` re-renders
- Updates PrimeNG translations via `PrimeNG.setTranslation()`
- Sets `<html lang="xx">` for accessibility/SEO

### 4.3 The `injectT()` Pattern

**File**: `core/i18n/inject-t.ts`

The primary pattern for all frontend translations. Returns a signal-reactive translation function:

```typescript
export type TranslateFn = (key: string, params?: Record<string, unknown>) => string;

export function injectT(): TranslateFn {
  const transloco = inject(TranslocoService);
  const lang = toSignal(transloco.langChanges$, {
    initialValue: transloco.getActiveLang(),
  });

  return (key: string, params?: Record<string, unknown>): string => {
    lang(); // Establishes signal dependency → re-renders on language change
    return transloco.translate(key, params);
  };
}
```

**Usage by context**:

| Context                | Pattern                              | Example                                             |
| ---------------------- | ------------------------------------ | --------------------------------------------------- |
| **Components (field)** | `protected readonly t = injectT();`  | Template: `{{ t('products.title') }}`               |
| **Services/Stores**    | `readonly #t = injectT();`           | `this.#t('toast.success')`                          |
| **Pure functions**     | Accept `t: TranslateFn` as parameter | `getMenuItems(session, subscription, t)`            |
| **Option arrays**      | Convert to `computed()` signals      | `stateOptions = computed(() => getOptions(this.t))` |

**Template examples**:

```html
<!-- Simple -->
{{ t('products.title') }}

<!-- Attribute binding -->
<input [placeholder]="t('productList.searchPlaceholder')" />

<!-- Parameterized -->
{{ t('productList.selectionBar', { count: selectedCount() }) }}

<!-- PrimeNG component -->
<p-button [label]="t('common.save')" icon="pi pi-check"></p-button>
```

**Why `injectT()` over alternatives?**:

- No wrapper `<div *transloco="let t">` polluting templates
- No pipe overhead
- Signal-reactive: auto re-renders on language change
- `TranslateFn` type can be passed to pure functions for testability
- Single `protected readonly t = injectT()` per component

**Exception**: `TranslocoTitleStrategy` uses `inject(TranslocoService)` directly because `TitleStrategy.updateTitle()` runs imperatively outside template context where signals have no consumers.

### 4.4 Accept-Language Interceptor

**File**: `core/i18n/language.interceptor.ts`

Every HTTP request carries the user's language:

```typescript
export const languageInterceptor: HttpInterceptorFn = (req, next) => {
  const lang = inject(LanguageService).currentLang();
  return next(req.clone({ setHeaders: { "Accept-Language": lang } }));
};
```

Position in the interceptor chain (from `app.config.ts`):

```
credentialsInterceptor → languageInterceptor → authInterceptor → loadingInterceptor → subscriptionStatusInterceptor → errorInterceptor
```

Placed **before** `authInterceptor` so even unauthenticated requests (login, registration, public endpoints) carry the language.

### 4.5 PrimeNG Locale

**File**: `core/i18n/primeng-locale.ts`

Exports `getPrimeNGTranslation(lang: SupportedLang): Translation` with locale-specific strings for:

- Calendar: day/month names, date format (`dd.mm.yy` for TR, `mm/dd/yy` for EN, `dd.mm.yy` for DE)
- Paginator: row labels, "of", page info
- Filter operators: comparisons, date filters
- Dialog labels: OK, Cancel, Close
- Password strength: Weak, Medium, Strong
- Empty states: "No results found", "No available options"
- File upload: progress labels, file units
- First day of week: Monday (TR/DE), Sunday (EN)

Applied by `LanguageService.applyLang()` → `primeNG.setTranslation(...)`.

### 4.6 Angular Locale & Formatting Pipes

Three Angular locales are registered at bootstrap in `app.config.ts`:

```typescript
registerLocaleData(localeTr, "tr-TR");
registerLocaleData(localeEn, "en-US");
registerLocaleData(localeDe, "de-DE");
```

`LOCALE_ID` is provided dynamically:

```typescript
{ provide: LOCALE_ID, useFactory: () => inject(LanguageService).currentLang() }
```

Since `LOCALE_ID` is evaluated **once at bootstrap**, `LanguageService.setLanguage()` triggers a page reload to pick up the new locale. This ensures Angular's built-in pipes (`DatePipe`, `CurrencyPipe`, `DecimalPipe`) use the correct locale.

### 4.7 Route Titles (TranslocoTitleStrategy)

**File**: `core/i18n/transloco-title.strategy.ts`

Registered in `app.config.ts`:

```typescript
{ provide: TitleStrategy, useClass: TranslocoTitleStrategy }
```

Route `title` property holds a translation key:

```typescript
{ path: 'login', title: 'login', loadComponent: () => import('./login') }
```

The strategy resolves it under the `routes.*` namespace:

```typescript
override updateTitle(snapshot: RouterStateSnapshot): void {
  const titleKey = this.buildTitle(snapshot);
  if (titleKey) {
    const translated = this.transloco.translate(`routes.${titleKey}`);
    this.title.setTitle(`${translated} | KuyumSmart`);
  } else {
    this.title.setTitle('KuyumSmart');
  }
}
```

Result: browser tab shows `"Giriş | KuyumSmart"` (TR), `"Login | KuyumSmart"` (EN), `"Anmeldung | KuyumSmart"` (DE).

### 4.8 Translation JSON Files

**Location**: `src/angular/public/assets/i18n/`

| File         | Language |
| ------------ | -------- |
| `tr-TR.json` | Turkish  |
| `en-US.json` | English  |
| `de-DE.json` | German   |

**Key format** — flat dot-notation (not nested objects):

```json
{
  "common.save": "Kaydet",
  "common.cancel": "İptal",
  "nav.home": "Ana Sayfa",
  "nav.products": "Ürünler",
  "products.title": "Ürünler",
  "products.createSuccess": "Ürün başarıyla oluşturuldu.",
  "validation.required": "{{field}} alanı zorunludur.",
  "confirm.deleteTitle": "Silme Onayı",
  "confirm.deleteMessage": "Bu kaydı silmek istediğinize emin misiniz?",
  "routes.login": "Giriş",
  "routes.home": "Ana Sayfa",
  "toast.success": "Başarılı",
  "errors.suspendedWrite": "Aboneliğiniz askıya alındı..."
}
```

**Parameterized keys** use `{{param}}` syntax (Transloco convention):

```json
{
  "productList.selectionBar": "{{count}} ürün seçildi",
  "validation.minLength": "{{field}} en az {{min}} karakter olmalıdır."
}
```

**Naming convention**: `{feature}.{context}.{element}`

| Prefix           | Usage                                |
| ---------------- | ------------------------------------ |
| `common.*`       | Shared actions/labels (save, cancel) |
| `nav.*`          | Navigation menu items                |
| `routes.*`       | Browser tab titles                   |
| `auth.*`         | Auth-related actions (logout)        |
| `authPage.*`     | Login/register page                  |
| `products.*`     | Products feature                     |
| `productList.*`  | Product list page specifics          |
| `productForm.*`  | Product form dialog specifics        |
| `productTrash.*` | Product trash page                   |
| `confirm.*`      | Confirmation dialogs                 |
| `toast.*`        | Toast notification summaries         |
| `validation.*`   | Frontend validation messages         |
| `errors.*`       | API error fallback messages          |
| `subscription.*` | Subscription feature                 |
| `profilePage.*`  | Profile page                         |
| `home.*`         | Home/dashboard page                  |
| `rateBar.*`      | Exchange rate bar                    |
| `app.*`          | App shell (navbar, footer)           |

---

## 5. Language Detection Flow

```
┌──────────────────────────────┐
│       User Opens App         │
└──────────┬───────────────────┘
           │
           ▼
┌──────────────────────────────┐
│  Check localStorage(ks_lang) │
│  Found?                      │
│  ├─ YES → Use stored lang    │
│  └─ NO  → navigator.language │
│           Supported?          │
│           ├─ YES → Use it    │
│           └─ NO  → en-US     │
└──────────┬───────────────────┘
           │
           ▼
┌──────────────────────────────┐
│  provideAppInitializer #1:   │
│  LanguageService.init()      │
│  ─ Load translation JSON     │
│  ─ Set Transloco active lang │
│  ─ Set PrimeNG translation   │
│  ─ Set <html lang="xx">     │
└──────────┬───────────────────┘
           │
           ▼
┌──────────────────────────────┐
│  provideAppInitializer #3:   │
│  AuthService.initialize()    │
│  Cookie valid?               │
│  ├─ YES → Fetch profile      │
│  │  syncFromProfile(pref)    │
│  │  Different from current?  │
│  │  ├─ YES → setLanguage()   │
│  │  │  (save + reload)       │
│  │  └─ NO  → Keep current    │
│  └─ NO  → Stay unauthed     │
│           (keep detected)    │
└──────────┬───────────────────┘
           │
           ▼
┌──────────────────────────────┐
│  User changes lang manually  │
│  (profile page or auth card) │
│  1. localStorage updated     │
│  2. Page reloads             │
│  3. LOCALE_ID picks up new   │
│  4. All pipes/templates OK   │
│  5. Accept-Language on all   │
│     future API requests      │
└──────────────────────────────┘
```

**Language selector** is available on:

- **Auth card** (login/register pages) — flag buttons at the bottom
- **Profile page** — dropdown (persists preference to backend via `ApplicationUser.PreferredLanguage`)

---

## 6. How To: Common Tasks

### 6.1 Add a New Translation Key

**Frontend**:

1. Add the key to all three files in `src/angular/public/assets/i18n/`:
   ```json
   // tr-TR.json
   "feature.newKey": "Yeni değer"
   // en-US.json
   "feature.newKey": "New value"
   // de-DE.json
   "feature.newKey": "Neuer Wert"
   ```
2. Use in component: `{{ t('feature.newKey') }}` or `this.t('feature.newKey')`

**Backend**:

1. Add the key to all three files in `Api/Resources/Localization/`:
   ```json
   // AppTranslations.en.json
   "Feature.NewKey": "English message"
   // AppTranslations.tr.json
   "Feature.NewKey": "Türkçe mesaj"
   // AppTranslations.de.json
   "Feature.NewKey": "Deutsche Nachricht"
   ```
2. Use via `localizer["Feature.NewKey"]` in validators or `ILocalizer["Feature.NewKey"]` in services.

### 6.2 Add a New Domain Error

1. Define the error with an **English** `DeveloperMessage`:
   ```csharp
   public static readonly Error SomeError = Error.Validation(
       "Feature.SomeError", "English fallback message.");
   ```
2. For parameterized errors:
   ```csharp
   public static Error SomeError(int id) => Error.NotFound(
       "Feature.SomeError", "Item with ID {0} was not found.", id);
   ```
3. Add `"Feature.SomeError"` key to all three `AppTranslations.*.json` files with appropriate translations.

### 6.3 Add a New Validator with Localized Messages

```csharp
public class MyCommandValidator : AbstractValidator<MyCommand>
{
    public MyCommandValidator(ILocalizer localizer)
    {
        // Built-in rules auto-translate — no .WithMessage() needed
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(200)
            .WithName(localizer["PropertyName.Name"]);

        // Custom business rule — use ILocalizer
        RuleFor(x => x.Amount)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Amount.MustBePositive"])
            .WithName(localizer["PropertyName.Amount"]);
    }
}
```

Add `PropertyName.Name`, `PropertyName.Amount`, and `Validation.Amount.MustBePositive` to all three `AppTranslations.*.json`.

### 6.4 Add a New Language

1. **Backend**: Create `Api/Resources/Localization/AppTranslations.{culture}.json` with all keys translated.
2. **Backend**: Add the new locale to `LanguageCodes.cs` and the `supported` array in `Program.cs`.
3. **Frontend**: Create `src/angular/public/assets/i18n/{locale}.json` with all keys translated.
4. **Frontend**: Add the locale to `availableLangs` in `app.config.ts`.
5. **Frontend**: Add locale data: `import locale from '@angular/common/locales/{xx}'; registerLocaleData(locale, '{xx-XX}');`
6. **Frontend**: Add PrimeNG translations in `primeng-locale.ts`.
7. **Frontend**: Update `LanguageService.normalize()` to map the new language code.
8. **Frontend**: Add the language option to both language selectors:
   - `auth-card.ts` (login/register pages)
   - `user-profile.ts` (profile page — persists to backend via `PreferredLanguage`)

### 6.5 Translate a New Component

```typescript
import { injectT } from "@core/i18n";

@Component({
  /* ... */
})
export class MyComponent {
  protected readonly t = injectT();
}
```

```html
<h1>{{ t('myFeature.title') }}</h1>
<p-button [label]="t('common.save')"></p-button>
```

For option arrays that include translated labels, use `computed()`:

```typescript
readonly options = computed(() => getOptions(this.t));
```

Template: `[options]="options()"` (call signal, not reference).

---

## 7. Design Decisions & Constraints

### Database Content is Not Translated

Product names, store names, and user-entered data remain in the language the user entered. A German user browsing a Turkish store sees Turkish product names with a German UI. This is expected for a B2B tool where store owners manage their own data.

### Currency & Number Formatting

Tenants choose a `DisplayCurrency` (`TRY`, `USD`, or `EUR`) stored via `Tenant.PreferredCurrency`. Prices are calculated and displayed in the tenant's preferred currency. Both the number format and cursor symbol are locale-dependent:

| Context   | TR format    | EN format   | DE format    |
| --------- | ------------ | ----------- | ------------ |
| TRY price | `1.234,56 ₺` | `₺1,234.56` | `1.234,56 ₺` |
| USD price | `1.234,56 $` | `$1,234.56` | `1.234,56 $` |
| EUR price | `1.234,56 €` | `€1,234.56` | `1.234,56 €` |
| Weight    | `3,75 gr`    | `3.75 g`    | `3,75 g`     |

Angular's `LOCALE_ID` (set at bootstrap via `LanguageService.currentLang()`) drives built-in pipe formatting. PrimeNG `InputNumber` needs an explicit `[locale]` binding — v22 made it a signal input, so it cannot be defaulted from a directive; every `p-inputnumber` binds the component's `LOCALE_ID`.

### Language Switch Requires Page Reload

`LOCALE_ID` is a DI token evaluated once at bootstrap. Angular's built-in pipes freeze with the initial value. `LanguageService.setLanguage()` persists to `localStorage` and reloads the page so the new `LOCALE_ID` is picked up correctly.

### User Language Preference

`ApplicationUser.PreferredLanguage` (nullable `string?`) stores the user's explicitly chosen language as a BCP 47 code. If `null`, the user hasn't made a choice and the system falls back to browser language detection. When set, it overrides browser detection after login via `syncFromProfile()`.

### Error Display Flow

Backend API errors arrive **already localized** in the user's language (via `Accept-Language` header). The frontend displays `detail` from the `ProblemDetails` response directly — no client-side error translation needed. Frontend-only messages (generic fallbacks, subscription warnings) use Transloco.

---

## 8. File Reference

### Backend

| File                                                           | Purpose                                                             |
| -------------------------------------------------------------- | ------------------------------------------------------------------- |
| `Domain/Common/LanguageCodes.cs`                               | BCP 47 language constants (`tr-TR`, `en-US`, `de-DE`)               |
| `Domain/Common/Error.cs`                                       | Error record with `Parameters` and `FormatMessage()`                |
| `Domain/*/​*Errors.cs`                                         | Static error definitions per entity                                 |
| `Application/Common/Interfaces/Localization/ILocalizer.cs`     | Unified localization interface                                      |
| `Infrastructure/Localization/AppTranslations.cs`               | Marker class for `IStringLocalizer`                                 |
| `Infrastructure/Localization/Localizer.cs`                     | `ILocalizer` implementation                                         |
| `Infrastructure/Localization/LocalizationServiceExtensions.cs` | DI registration (`AddJsonLocalization`, `AddSingleton<ILocalizer>`) |
| `Infrastructure/Identity/LocalizedIdentityErrorDescriber.cs`   | Identity errors using `IStringLocalizer<AppTranslations>`           |
| `Infrastructure/Identity/ApplicationUser.cs`                   | `PreferredLanguage` property                                        |
| `Api/Resources/Localization/AppTranslations.{en\|tr\|de}.json` | Backend translation files                                           |
| `Api/Common/CustomResults.cs`                                  | Error → `ProblemDetails` with localization                          |
| `Api/Program.cs`                                               | `RequestLocalizationOptions` + `CustomResults.Configure`            |

### Frontend

| File                                            | Purpose                                                           |
| ----------------------------------------------- | ----------------------------------------------------------------- |
| `core/i18n/inject-t.ts`                         | `injectT()` factory + `TranslateFn` type                          |
| `core/i18n/language.service.ts`                 | Language management (signal, localStorage, reload)                |
| `core/i18n/language.interceptor.ts`             | `Accept-Language` HTTP interceptor                                |
| `core/i18n/primeng-locale.ts`                   | PrimeNG `Translation` objects per language                        |
| `core/i18n/transloco-http.loader.ts`            | Transloco JSON file loader                                        |
| `core/i18n/transloco-title.strategy.ts`         | Route title translation strategy                                  |
| `core/i18n/index.ts`                            | Barrel exports                                                    |
| `core/constants/language-codes.ts`              | ISO 639-1 short codes (legacy — currently unused, see note below) |
| `core/ui/error.store.ts`                        | Parses localized ProblemDetails for UI display                    |
| `public/assets/i18n/{tr-TR\|en-US\|de-DE}.json` | Frontend translation files                                        |
| `app.config.ts`                                 | Transloco provider, `LOCALE_ID`, locale registration              |
| `core/services/toast.helper.ts`                 | Toast with translated summaries                                   |
| `core/services/confirm-dialog.helper.ts`        | Confirmation dialogs with translated messages                     |
| `core/layout/menu-items.ts`                     | Navigation items accepting `TranslateFn`                          |

### App Initializer Order (from `app.config.ts`)

1. `LanguageService.init()` — Load translations first (prevents FOUC)
2. `ThemeService` — Apply theme
3. `AuthService.initialize()` — Restore session, sync language from profile

---

## 9. Future Considerations

### Pluralization Support

Currently deferred. If needed, install `@jsverse/transloco-messageformat`:

```bash
npm install @jsverse/transloco-messageformat messageformat
```

```json
{
  "products.count": "{count, plural, =0 {No products} one {1 product} other {{count} products}}"
}
```

This adds ICU MessageFormat support for complex plural rules.

### RTL Language Support

Adding an RTL language (Arabic, Hebrew) would require:

- CSS `direction: rtl` based on active language
- PrimeNG RTL configuration
- Tailwind RTL plugin (`tailwindcss-rtl` or logical properties)
- Testing all layouts for bidirectional correctness

### Lazy-Loaded Translation Scopes

For large applications, Transloco supports [scoped translations](https://jsverse.github.io/transloco/docs/scope-configuration) loaded per-route. Currently, all translations are in one file per language (~200+ keys). If this grows significantly, splitting into feature scopes (e.g., `admin.json`, `products.json`) could reduce initial bundle size.

### Server-Side User Language Preference in API Responses

`ApplicationUser.PreferredLanguage` is currently used for frontend sync only. A future enhancement could use it server-side: if the `Accept-Language` header is absent or generic, the API could fall back to the user's stored preference for authenticated requests.

### Translation Management Tooling

As the translation file count grows, consider adopting a translation management system (Crowdin, Lokalise, Phrase) for:

- Professional translator workflows
- Translation memory and consistency
- Missing key detection
- Machine-assisted translations with human review

### Hard-Coded Error Fallback Strings

`ApiErrorHandlerService` (the frontend error interceptor) contains a few hard-coded fallback strings for edge cases (generic validation error heading, 403 message, network error). These should be migrated to Transloco keys for full localization coverage.

### Legacy `language-codes.ts` Cleanup

`core/constants/language-codes.ts` exports ISO 639-1 short codes (`tr`, `en`, `de`) and is re-exported from the barrel `index.ts`, but is not imported by any active code. It should be either deleted or updated to use BCP 47 tags consistent with the rest of the codebase.
