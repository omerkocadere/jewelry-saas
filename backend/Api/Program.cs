using KuyumSmart.Api.Extensions;
using KuyumSmart.Infrastructure.Data.Seeders;
using Serilog;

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

// Add custom extensions
builder.Services.AddExceptionHandling();
builder.Services.AddSecurity();
builder.Services.AddOpenApiWithSecurity();
builder.Services.AddCorsPolicy();

var app = builder.Build();

// Seed database (roles and SuperAdmin)
await DatabaseSeeder.SeedAsync(app.Services);

// Configure the HTTP request pipeline
app.UseExceptionHandling();
app.UseSecurity();
app.UseOpenApiWithSecurity();
app.UseCorsPolicy();

// Add Serilog request logging
app.UseSerilogRequestLogging();

app.UseHttpsRedirection();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapEndpoints();

// SPA fallback routing - for Angular client-side routes
// Creates the lowest priority (int.MaxValue) endpoint with the pattern {*path:nonfile}
// Returns index.html when directly accessing or refreshing Angular routes
app.MapFallbackToFile("index.html");

await app.RunAsync();
