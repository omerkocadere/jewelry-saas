# Function to log messages with timestamp
function Log {
    param ([string]$message)
    $timestamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    Write-Host "[$timestamp] $message"
}

# Get the current script directory
$scriptDir = $PSScriptRoot

# Set paths (relative to script directory)
$angularClientPath = Join-Path $scriptDir "angular"                        # Angular frontend
$WebApiPath = Join-Path $scriptDir "backend\Api"                           # Main Web API

# Start Angular Client
Log "Checking Angular dependencies in '$angularClientPath'..."
cd $angularClientPath
if (!(Test-Path "node_modules")) {
    Log "node_modules not found. Running npm install..."
    npm install --legacy-peer-deps
}

Log "Starting Angular client with npm run dev..."
wt -w 0 -d "$angularClientPath" --title "Angular Client" pwsh -NoExit -Command "ng serve"	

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