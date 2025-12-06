using RateAgent.Endpoints;
using RateAgent.Extensions;
using Serilog;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();
Log.Information("RateAgent starting up...");

var builder = WebApplication.CreateBuilder(args);

// Configure Serilog
builder.Host.UseSerilog(
    (context, services, configuration) =>
        configuration
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
);

builder.Services.AddRateAgentServices(builder.Configuration);
builder.Services.AddOpenApiConfiguration();

var app = builder.Build();

// Request logging
app.UseSerilogRequestLogging(options =>
{
    options.MessageTemplate =
        "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000}ms";
});

if (app.Environment.IsDevelopment())
{
    app.UseOpenApiConfiguration();
}

// Map endpoints
app.MapHealthEndpoints();
app.MapRateEndpoints();
app.MapGet("/", () => Results.Redirect("/health")).ExcludeFromDescription();

Log.Information("RateAgent configured, starting web host...");
await app.RunAsync();

Log.Information("RateAgent shut down");
await Log.CloseAndFlushAsync();
