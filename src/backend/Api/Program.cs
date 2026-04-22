using DotNetEnv;
using KuyumSmart.Api.Extensions;
using KuyumSmart.Infrastructure.Data.Seeders;
using Serilog;

// Load .env if present. TraversePath() finds the nearest .env by walking up from CWD.
// NoClobber() ensures OS/IIS/CI environment variables always take precedence over .env values.
Env.TraversePath().NoClobber().Load();

var builder = WebApplication.CreateBuilder(args);

// Configure Serilog early
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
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
builder.Services.AddSecurity();
builder.Services.AddOpenApiWithSecurity();
builder.Services.AddCorsPolicy(builder.Configuration);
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

// 2. HSTS — placed immediately after exception handling so ALL responses (including
// static files) carry the Strict-Transport-Security header in production.
// Must precede UseHttpsRedirection, UseStaticFiles, and UseSecurity.
if (!app.Environment.IsDevelopment())
    app.UseHsts();

// 3. Swagger/OpenAPI (development only)
app.UseOpenApiWithSecurity();

// 4. Request logging - early in pipeline for complete request/response logging
app.UseObservabilityRequestLogging();

// 5. HTTPS redirection - before components that consume the URL
app.UseHttpsRedirection();

// 6-7. Static files - early in pipeline to short-circuit static file requests
// No authentication/CORS needed for static files (wwwroot)
app.UseDefaultFiles();
app.UseStaticFiles();

// 8. CORS - MUST be after static files, before authentication
// Per Microsoft: "Before components that use CORS"
// https://learn.microsoft.com/en-us/aspnet/core/security/cors?view=aspnetcore-10.0#cors-with-named-policy-and-middleware
app.UseCorsPolicy();

// 9. Request localization — sets CultureInfo from Accept-Language header
// MUST be before authentication so that error messages in auth pipeline are localized.
app.UseRequestLocalization();

// 10. Security: rate limiting (drop brute-force before auth) + authentication
// Note: HSTS is applied at step 2 so static files also receive the header.
app.UseSecurity();

// 11. Observability enrichment — after auth so that user claims are available to log enrichers
app.UseIdentityEnrichment();

// 12. Business rule enforcement — subscription access gates (Full / ReadOnly / PaymentOnly)
app.UseSubscriptionPolicy();

// 13. Authorization — resolves authorization policies after all enrichment and business rules
app.UseAuthorization();

app.MapEndpoints();
app.MapHealthCheckEndpoints();

// SPA fallback routing - for Angular client-side routes
// Creates the lowest priority (int.MaxValue) endpoint with the pattern {*path:nonfile}
// Returns index.html when directly accessing or refreshing Angular routes
app.MapFallbackToFile("index.html");

await app.RunAsync();
