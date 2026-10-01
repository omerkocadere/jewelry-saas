using DotNetEnv;
using KuyumSmart.Infrastructure.Data.Seeders;
using Serilog;

// Load .env if present. TraversePath() finds the nearest .env by walking up from CWD.
// NoClobber() ensures OS/IIS/CI environment variables always take precedence over .env values.
Env.TraversePath().NoClobber().Load();

var builder = WebApplication.CreateBuilder(args);

// A single instance ID shared between the OTel SDK and the Serilog OTLP sink so that
// every trace, metric, and log record for this process carries the same service.instance.id.
// This enables Grafana exemplar / log-correlation queries across signals.
// Priority: OTEL_SERVICE_INSTANCE_ID env var (set per deployment) → MachineName (stable across restarts).
// Avoids the Guid.NewGuid() anti-pattern where every restart creates a new time series in Grafana.
var serviceInstanceId = Environment.GetEnvironmentVariable("OTEL_SERVICE_INSTANCE_ID") is { Length: > 0 } instanceId
    ? instanceId
    : Environment.MachineName;

// Configure Serilog early. The OpenTelemetry sink is added when an OTLP endpoint is configured;
// without one, this is a no-op so Serilog stays exactly as it was before observability was added.
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .ExcludingRateFeedPoll()
    .ConfigureSerilogOpenTelemetrySink(builder.Configuration, builder.Environment, serviceInstanceId)
    .CreateLogger();

// Use Serilog as the logging provider
builder.Host.UseSerilog();

Log.Information("Starting KuyumSmart Application");

// Add services to the container
builder.Services.AddApplication().AddInfrastructure(builder.Configuration, builder.Environment);

// Request localization — Accept-Language header sets CultureInfo.CurrentUICulture
// for IStringLocalizer<T> to serve responses in the requesting client's language.
// Default: English. Supported: tr-TR, en-US, de-DE (see LanguageCodes).
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    string[] supported = [LanguageCodes.Turkish, LanguageCodes.English, LanguageCodes.German];
    options.SetDefaultCulture(LanguageCodes.Default).AddSupportedCultures(supported).AddSupportedUICultures(supported);
    options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
});

// Add custom extensions
builder.Services.AddExceptionHandling();
builder.Services.AddOpenTelemetryObservability(builder.Configuration, builder.Environment, serviceInstanceId);
builder.Services.AddSecurity();
builder.Services.AddRateLimiting();
builder.Services.AddJsonDefaults();
builder.Services.AddOpenApiWithSecurity();
builder.Services.AddCorsPolicy(builder.Environment, builder.Configuration);
builder.Services.AddHealthCheckServices();

var app = builder.Build();

// Eagerly resolve singletons that perform startup validation in their constructor.
// ILocalizer: configures CustomResults for localized error responses.
// ICloudFrontSigningService: validates PEM format and partial CloudFront config.
CustomResults.Configure(app.Services.GetRequiredService<ILocalizer>());
app.Services.GetRequiredService<ICloudFrontSigningService>();

// Seed database (roles and SuperAdmin)
await DatabaseSeeder.SeedAsync(app.Services);

// Configure the HTTP request pipeline
// Middleware order is CRITICAL per Microsoft docs:
// https://learn.microsoft.com/en-us/aspnet/core/fundamentals/middleware/?view=aspnetcore-10.0#middleware-order

// 1. Exception handling - must be first to catch all errors
app.UseExceptionHandling();

// 2. Forwarded headers — must be before HSTS and HTTPS redirection so the correct scheme is known.
app.UseProxyHeaders();

// 3. HSTS — placed after ForwardedHeaders so the correct scheme is known.
// Applies to ALL responses (including static files) in production.
// Must precede UseHttpsRedirection, UseStaticFiles, and UseAuthentication.
if (!app.Environment.IsDevelopment())
    app.UseHsts();

// 3b. Security response headers (nosniff / anti-clickjacking / referrer) — placed before
// static files so wwwroot SPA assets are covered too. HSTS is emitted separately above.
app.UseSecurityHeaders();

// 4. Swagger/OpenAPI (development only — gated inside UseOpenApiWithSecurity)
app.UseOpenApiWithSecurity();

// 5. Request logging - early in pipeline for complete request/response logging
app.UseObservabilityRequestLogging();

// 6. HTTPS redirection - before components that consume the URL
app.UseHttpsRedirection();

// 7-8. Static files - early in pipeline to short-circuit static file requests
// No authentication/CORS needed for static files (wwwroot)
app.UseDefaultFiles();
app.UseStaticFiles();

// 9. CORS - MUST be after static files, before authentication
// Per Microsoft: "Before components that use CORS"
// https://learn.microsoft.com/en-us/aspnet/core/security/cors?view=aspnetcore-10.0#cors-with-named-policy-and-middleware
app.UseCorsPolicy();

// 10. Request localization — sets CultureInfo from Accept-Language header
// MUST be before authentication so that error messages in auth pipeline are localized.
app.UseRequestLocalization();

// 11. Authentication — populates HttpContext.User for everything below.
app.UseAuthentication();

// 12. Observability enrichment — straight after authentication and before the rate limiter, so a
// request the limiter rejects still logs who sent it.
app.UseIdentityEnrichment();

// 13. Rate limiting — after authentication so the limiter can partition authenticated traffic by
// user/tenant claims. Brute-force protection is not weakened by that: authenticating an anonymous
// login POST is cheap (no cookie to validate), and the costly Identity work (password verify,
// lockout, DB) lives in the login handler, which still runs behind the limiter.
app.UseRateLimiter();

// 14. Business rule enforcement — subscription access gates (Full / ReadOnly / PaymentOnly)
app.UseSubscriptionPolicy();

// 14b. SSE shutdown — a Server-Sent Events request ends when the server stops, not only when its client
//      leaves. Anywhere before the endpoints; next to the other request-wide rules.
app.UseStreamShutdown();

// 15. Authorization — resolves authorization policies after all enrichment and business rules
app.UseAuthorization();

// 16. Hangfire dashboard (SuperAdmin) + recurring jobs — after auth so the dashboard filter sees User claims.
app.UseAiStudioBackgroundJobs();

app.MapEndpoints(typeof(Program).Assembly);
app.MapHealthCheckEndpoints();

// SEO: route-specific <title>/<meta description> for a few public entry points (/login,
// /register), read raw by crawlers that don't execute JS. Must precede the SPA fallback below.
app.UseSeoTitleOverrides();

// An unmatched /api route answers 404, and must not reach the SPA fallback below.
//
// That fallback's pattern is {*path:nonfile}, which catches every extensionless path — so a route
// the running binary does not register (mistyped, renamed, or simply older than the wwwroot beside
// it) used to be answered with index.html. Static files serve that with a 200 and an ETag, so the
// browser's next request revalidates into a 304 and hands the client its own cached HTML: Angular
// then reports "Http failure during parsing", which names neither the route nor a status and sends
// the reader looking for a serialization bug that does not exist. A 404 says the true thing.
//
// Both are fallbacks, so both sit at order int.MaxValue; this one wins because a literal `api`
// segment outranks a catch-all in route precedence.
//
// The path is named in the body rather than discarded: this endpoint answers precisely when nobody
// knows which route was meant, and it is the one fact the reader needs. Nullable because a catch-all
// also matches `/api` itself, and a required parameter with nothing to bind would answer 400.
app.MapFallback(
    "/api/{*path}",
    (string? path) =>
        Results.Problem(
            title: "Endpoint not found",
            detail: $"No API endpoint matches /api/{path}.",
            statusCode: StatusCodes.Status404NotFound
        )
);

// SPA fallback routing - for Angular client-side routes
// Creates the lowest priority (int.MaxValue) endpoint with the pattern {*path:nonfile}
// Returns index.html when directly accessing or refreshing Angular routes
app.MapFallbackToFile("index.html");

await app.RunAsync();
