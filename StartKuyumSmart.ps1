param(
    [switch]$WithObservability   # Brings up local Aspire Dashboard (docker-compose.observability.yml)
)

# Function to log messages with timestamp
function Log {
    param ([string]$message)
    $timestamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    Write-Host "[$timestamp] $message"
}

# Get the current script directory
$scriptDir = $PSScriptRoot

# Set paths (relative to script directory)
$angularClientPath = Join-Path $scriptDir "src\angular"                         # Angular frontend
$WebApiPath = Join-Path $scriptDir "src\backend\Api"                  # Main Web API
$observabilityCompose = Join-Path $scriptDir "docker-compose.observability.yml"

if ($WithObservability) {
    Log "Starting Aspire Dashboard (OTLP collector) on http://localhost:18888 ..."
    docker compose -f "$observabilityCompose" up -d | Out-Null
    Log "OTLP HTTP endpoint: http://localhost:4318  |  gRPC: http://localhost:4317"
    # Make the API export to the local dashboard for this session.
    $env:OTEL_EXPORTER_OTLP_ENDPOINT = "http://localhost:4318"
}

# Start Angular Client
Log "Checking Angular dependencies in '$angularClientPath'..."
Push-Location $angularClientPath
if (!(Test-Path "node_modules")) {
    Log "node_modules not found. Running npm install..."
    npm install --legacy-peer-deps
}
Pop-Location

Log "Starting Angular client..."
wt -w 0 -d "$angularClientPath" --title "Angular Client" pwsh -NoExit -Command "npm start"

# Start .NET API in a new terminal
Log "Starting main Web API..."
wt -w 0 -d "$WebApiPath" --title "WebApi" pwsh -NoExit -Command "dotnet watch"
Start-Sleep -Milliseconds 500

# Start Cloudflare tunnel (uses config.yml for tunnel configuration)
Log "Starting Cloudflare tunnel (reading from config.yml)..."
wt -w 0 --title "Cloudflare Tunnel" pwsh -NoExit -Command "cloudflared tunnel run kuyumsmart"
Start-Sleep -Milliseconds 500

Log "Core development environment started (Angular Client + Web API + Cloudflare tunnel)."
Log ""

Read-Host "Press Enter to exit"