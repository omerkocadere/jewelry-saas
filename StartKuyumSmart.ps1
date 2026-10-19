<#
.SYNOPSIS
    Starts KuyumSmart on this machine, and asks how: development on this machine, development reachable from a phone,
    PRODUCTION — or applies the PROD database's missing migrations.

.DESCRIPTION
    1  Development · this machine — the test database (KuyumSmartTest), no tunnel. The frontend talks to
       localhost:5122 straight (`npm run start:local`).
    2  Development · from a phone too — the test database, plus the Cloudflare tunnel: frontend.kuyumsmart.com and
       api.kuyumsmart.com reach this machine, which is what a phone needs (QR scan, mobile AI Studio).
    3  PRODUCTION · this machine — asks for "PROD" first. Everything it does is REAL:
         - ASPNETCORE_ENVIRONMENT=Production: the PROD database (ProdConnection in src/backend/Api/.env), and
           appsettings.Production.json, whose Invoicing:AllowLive=true unlocks "Gerçek fatura".
         - AllowedHosts=* : Production answers any host but app.kuyumsmart.com.tr with "400 Invalid Hostname".
         - Cors__AllowedOrigins__0=http://localhost:4201 : Production answers an origin off its allowlist with nothing.
         - BackgroundWork__Enabled=false : the prod server works Hangfire's queues and runs the sweeps; this process
           takes none of it, or it would run the server's jobs with this build and every sweep twice.
         - It refuses to start while the PROD database lacks a migration: Production applies none at startup.
       No tunnel here: Production's session cookie is SameSite=Lax, and the browser never sends it from localhost to
       api.kuyumsmart.com, another site — so the frontend talks to localhost:5122 straight, as in 1.
    4  PRODUCTION · apply migrations — finds what the PROD database lacks, says in one line what each migration does
       and points out anything that can lose data (a dropped table or column, a changed column type, a delete), then
       asks for "PROD", has the RFID app back PROD up (a COPY_ONLY backup, opened as the KuyumSmartBackup database —
       PROD_BACKUP_TOKEN in src/backend/Api/.env), and applies them only once that backup says it succeeded. The SQL it read is kept beside the run. Before a release that carries one,
       the order is: app_offline.htm into the site, this, the new files, app_offline.htm out — so old code never meets
       the new tables, nor new code the old ones.

    Each part opens in its own Windows Terminal tab; the production settings live only in the backend's tab. This
    window stays open: it says which environment is running and when each part is ready, and closes them all on "K".

.PARAMETER Mode
    Skips the menu: Local, Phone, Prod or Migrate. Prod and Migrate still ask for their confirmation.

.PARAMETER WithObservability
    Also brings up the local Aspire Dashboard (docker-compose.observability.yml) and points the backend at it.
#>
param(
    [ValidateSet("Local", "Phone", "Prod", "Migrate")]
    [string]$Mode,
    [switch]$WithObservability
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$angularPath = Join-Path $PSScriptRoot "src\angular"
$apiPath = Join-Path $PSScriptRoot "src\backend\Api"
$apiPort = 5122
$webPort = 4201

# Opened for this script alone — a double-click, a shortcut: the window would vanish with whatever it last said.
$ownWindow = ([Environment]::GetCommandLineArgs() -join " ") -like "*$PSCommandPath*"

# What PRODUCTION on this machine sets — in the backend's tab only (see the header for why each one).
$prodEnvironment = [ordered]@{
    ASPNETCORE_ENVIRONMENT  = "Production"
    ASPNETCORE_URLS         = "http://localhost:$apiPort"
    AllowedHosts            = "*"
    Cors__AllowedOrigins__0 = "http://localhost:$webPort"
    BackgroundWork__Enabled = "false"
}

$modes = [ordered]@{
    Local   = @{ Key = "1"; Group = "Geliştirme"; Title = "sadece bu bilgisayar"; Color = "Cyan"; Detail = "Test veritabanı · tünel yok · ekran → localhost:$apiPort" }
    Phone   = @{ Key = "2"; Group = "Geliştirme"; Title = "telefondan da"; Color = "Cyan"; Detail = "Test veritabanı · Cloudflare tüneli · QR ve telefon testi" }
    Prod    = @{ Key = "3"; Group = "PROD"; Title = "bu bilgisayarda aç"; Color = "Red"; Detail = "PROD veritabanı · gerçek fatura · arka plan işi yok" }
    Migrate = @{ Key = "4"; Group = "PROD"; Title = "migration uygula"; Color = "Red"; Detail = "Eksikleri bulur, ne yaptığını özetler, onayla uygular" }
}

# ─── Drawing ──────────────────────────────────────────────────────────────────

$boxWidth = 66
$turkish = [Globalization.CultureInfo]::GetCultureInfo("tr-TR")

function Write-BoxTop {
    param([string]$Title, [string]$Color = "DarkGray")
    $label = "─ $Title "
    Write-Host ("  ╭" + $label + ("─" * [Math]::Max(0, $boxWidth - 2 - $label.Length)) + "╮") -ForegroundColor $Color
}

function Write-BoxBottom {
    param([string]$Color = "DarkGray")
    Write-Host ("  ╰" + ("─" * ($boxWidth - 2)) + "╯") -ForegroundColor $Color
}

# One row of a box, from text/colour pairs: Write-BoxRow -Border Red -Parts "1  ", "White", "PROD", "Red"
function Write-BoxRow {
    param([string]$Border = "DarkGray", [string[]]$Parts = @())
    $text = ""
    Write-Host "  │ " -ForegroundColor $Border -NoNewline
    for ($i = 0; $i -lt $Parts.Count; $i += 2) {
        Write-Host $Parts[$i] -ForegroundColor $Parts[$i + 1] -NoNewline
        $text += $Parts[$i]
    }
    Write-Host (" " * [Math]::Max(0, $boxWidth - 4 - $text.Length)) -NoNewline
    Write-Host " │" -ForegroundColor $Border
}

function Write-Step {
    param([string]$Text, [string]$Mark = "›", [string]$Color = "DarkGray")
    Write-Host "  $Mark " -ForegroundColor $Color -NoNewline
    Write-Host $Text
}

function Exit-Script {
    param([int]$Code)
    if ($ownWindow) { Read-Host "  Kapatmak için Enter" | Out-Null }
    exit $Code
}

function Stop-WithError {
    param([string[]]$Lines)
    Write-Host ""
    foreach ($line in $Lines) { Write-Host "  $line" -ForegroundColor Red }
    Write-Host ""
    Exit-Script 1
}

function Get-FullTitle { param([string]$Name) "$($modes[$Name].Group) · $($modes[$Name].Title)" }

# ─── Menu and confirmation ────────────────────────────────────────────────────

function Read-Mode {
    Write-Host ""
    Write-BoxTop "KuyumSmart · nasıl açılsın?"
    $group = $null
    foreach ($name in $modes.Keys) {
        $m = $modes[$name]
        if ($m.Group -ne $group) {
            $group = $m.Group
            Write-BoxRow
            Write-BoxRow -Parts $group.ToUpper($turkish), $(if ($m.Color -eq "Red") { "Red" } else { "White" })
        }
        Write-BoxRow -Parts "  $($m.Key)  ", "White", ($m.Title.Substring(0, 1).ToUpper($turkish) + $m.Title.Substring(1)), $m.Color
        Write-BoxRow -Parts "     ", "Gray", $m.Detail, "DarkGray"
    }
    Write-BoxRow
    Write-BoxBottom
    Write-Host ""

    while ($true) {
        $answer = Read-Host "  Seçim [1-4, Enter = 1]"
        if ($null -eq $answer) { exit 1 }
        $answer = $answer.Trim()
        if ($answer -eq "") { $answer = "1" }
        $chosen = $modes.Keys | Where-Object { $modes[$_].Key -eq $answer }
        if ($chosen) { return $chosen }
        Write-Host "  1, 2, 3 ya da 4 yazın." -ForegroundColor Yellow
    }
}

function Confirm-Prod {
    param([string]$Title, [string[]]$Points)
    Write-Host ""
    Write-BoxTop $Title -Color Red
    Write-BoxRow -Border Red
    foreach ($point in $Points) { Write-BoxRow -Border Red -Parts "• ", "Red", $point, "White" }
    Write-BoxRow -Border Red
    Write-BoxBottom -Color Red
    Write-Host ""

    if ((Read-Host "  Devam etmek için PROD yazın") -cne "PROD") {
        Write-Host ""
        Write-Host "  İptal edildi." -ForegroundColor Yellow
        Exit-Script 1
    }
}

# ─── Ports, database ──────────────────────────────────────────────────────────

function Test-Port { param([int]$Port) [bool](Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) }

# A server already on the port would make the new one fail in its tab, out of sight — or, for a build, lock its files.
function Assert-PortsFree {
    param([int[]]$Ports)
    $busy = foreach ($port in $Ports) {
        $listener = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($listener) {
            $process = Get-Process -Id $listener.OwningProcess -ErrorAction SilentlyContinue
            "Port $port kullanımda ($($process.ProcessName), PID $($listener.OwningProcess)) — önce onu kapatın."
        }
    }
    if ($busy) { Stop-WithError $busy }
}

$script:built = $false

# The RFID app's endpoint: a COPY_ONLY backup of the PROD database, opened as KuyumSmartBackup. Its token lives in
# src/backend/Api/.env as PROD_BACKUP_TOKEN, never here.
$backupEndpoint = "https://rfid.kuyumsmart.com.tr/api/restoreTestDB"

function Get-EnvValue {
    param([string]$Name)
    $file = Join-Path $apiPath ".env"
    if (-not (Test-Path $file)) { return $null }
    foreach ($line in Get-Content $file) {
        if ($line -match "^\s*$([regex]::Escape($Name))\s*=\s*(.*)$") { return $Matches[1].Trim().Trim('"') }
    }
    $null
}

# A backup of PROD as it stands, or no migration: whatever the endpoint says, said here.
function Invoke-ProdBackup {
    $token = Get-EnvValue "PROD_BACKUP_TOKEN"
    if (-not $token) { Stop-WithError "src/backend/Api/.env içinde PROD_BACKUP_TOKEN yok: yedek alınamaz, migration uygulanmadı." }
    Write-Step "PROD veritabanının yedeği alınıyor (KuyumSmartBackup)…"
    $uri = "$backupEndpoint`?token=$([uri]::EscapeDataString($token))&type=backup"
    try { $answer = Invoke-RestMethod $uri -TimeoutSec 900 -UseBasicParsing }
    catch { Stop-WithError @("Yedek alınamadı, migration uygulanmadı:", $_.Exception.Message) }
    if ($answer.success -ne $true) {
        Stop-WithError @("Yedek alınamadı, migration uygulanmadı. Endpoint'in cevabı:", "$($answer.message) $($answer.error)".Trim())
    }
    Write-Step "Yedek alındı — cevap: $($answer.message)" -Mark "✓" -Color Green
}

# `dotnet ef` against the PROD database: the production settings for this one call, put back afterwards. The first
# call builds; the rest reuse that build.
function Invoke-ProdEf {
    param([string[]]$Arguments)
    $saved = @{}
    foreach ($name in $prodEnvironment.Keys) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name, "Process")
        [Environment]::SetEnvironmentVariable($name, $prodEnvironment[$name], "Process")
    }
    $efArguments = @("ef") + $Arguments + @("--project", "..\Infrastructure", "--startup-project", ".")
    if ($script:built) { $efArguments += "--no-build" }
    Push-Location $apiPath
    try {
        # Windows PowerShell turns a native command's stderr line into a terminating error under "Stop".
        $ErrorActionPreference = "Continue"
        $output = & dotnet @efArguments 2>&1 | ForEach-Object { "$_" }
        $exitCode = $LASTEXITCODE
    }
    finally {
        Pop-Location
        foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name], "Process") }
    }
    if ($exitCode -eq 0) { $script:built = $true }
    [pscustomobject]@{ Output = @($output); ExitCode = $exitCode }
}

# The migrations this build has, each marked applied or pending on the PROD database.
function Get-ProdMigrations {
    if ($script:built) { Write-Step "PROD veritabanının migration'ları yeniden okunuyor…" }
    else { Write-Step "Backend derleniyor, PROD veritabanının migration'ları soruluyor…" }
    $listed = Invoke-ProdEf @("migrations", "list")
    # Unreachable, EF still lists them all and exits 0 — only without the "(Pending)" marks, which would read as
    # "nothing missing".
    $blind = $listed.Output | Where-Object { $_ -match "Pending status not shown|Continuing without the information provided by the database" }
    if ($listed.ExitCode -ne 0 -or $blind) {
        $listed.Output | Where-Object { $_ -notmatch "warning NU\d+" } | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
        Stop-WithError "PROD veritabanına ulaşılamadı ya da migration'ları okunamadı — yukarıya bakın."
    }
    foreach ($line in $listed.Output) {
        if ($line -match '^\s*(\d{14}_\S+)(\s+\(Pending\))?\s*$') {
            [pscustomobject]@{ Name = $Matches[1]; Pending = [bool]$Matches[2] }
        }
    }
}

# What each migration in an EF script does, in a phrase, and every step that can lose data — so nobody has to read
# the SQL unless a step is flagged. An idempotent script puts each step of a migration in its own BEGIN … END; block
# under that migration's id, so a block nothing here names is still counted, as "diğer adım".
function Get-MigrationDigest {
    param([string]$SqlPath)
    $kinds = [ordered]@{
        'sp_rename'                                         = "ad değişikliği"
        '\bCREATE TABLE\b'                                  = "yeni tablo"
        '\bALTER TABLE\b.*\bADD\s+\['                       = "sütun ekleme"
        '\bALTER TABLE\b.*\bADD CONSTRAINT\b'               = "kısıt"
        '\bCREATE\s+(UNIQUE\s+)?(NONCLUSTERED\s+)?INDEX\b'  = "indeks"
        '\bDROP INDEX\b'                                    = "indeks kaldırma"
        '(?<!ON )\bUPDATE\s+\[?\w'                          = "veri güncelleme"
        '\bINSERT\s+INTO\s+(?!\[?__EFMigrationsHistory)'     = "veri ekleme"
    }
    # "ON DELETE CASCADE" on a foreign key deletes nothing now: only a statement that starts with DELETE does.
    $dangers = [ordered]@{
        '\bDROP TABLE\b'                   = "tablo silme"
        '\bDROP COLUMN\b'                  = "sütun silme"
        '\bALTER COLUMN\b'                 = "sütun tipi değişikliği"
        '(?<!ON )\bDELETE\s+(FROM\s+)?\[?\w' = "satır silme"
        '\bTRUNCATE TABLE\b'               = "tablo boşaltma"
    }

    $digest = [ordered]@{}
    $flagged = @()
    $current = $null
    $block = $null
    foreach ($line in Get-Content $SqlPath -Encoding UTF8) {
        if ($line -match "\[MigrationId\] = N'(\d{14}_[^']+)'") {
            $current = $Matches[1]
            if (-not $digest.Contains($current)) { $digest[$current] = [ordered]@{} }
            continue
        }
        $trimmed = $line.Trim()
        if ($null -eq $block) {
            if ($trimmed -eq "BEGIN") { $block = [System.Collections.Generic.List[string]]::new(); $depth = 1 }
            continue
        }
        # A migration's own SQL may open blocks of its own: only the END that closes the step's BEGIN ends it.
        if ($trimmed -match '^BEGIN$') { $depth++ }
        elseif ($trimmed -match '^END;?$') { $depth-- }
        if ($depth -gt 0) { $block.Add($line); continue }

        # The block's end: the migration's own bookkeeping row says nothing about it.
        $lines = $block
        $block = $null
        if (-not $current -or ($lines -join "`n") -match '__EFMigrationsHistory') { continue }
        $named = $false
        foreach ($blockLine in $lines) {
            foreach ($pattern in $kinds.Keys) {
                if ($blockLine -match $pattern) { $digest[$current][$kinds[$pattern]] = 1 + [int]$digest[$current][$kinds[$pattern]]; $named = $true }
            }
            foreach ($pattern in $dangers.Keys) {
                if ($blockLine -match $pattern) {
                    $digest[$current][$dangers[$pattern]] = 1 + [int]$digest[$current][$dangers[$pattern]]
                    $named = $true
                    $snippet = $blockLine.Trim()
                    if ($snippet.Length -gt 90) { $snippet = $snippet.Substring(0, 87) + "…" }
                    $flagged += [pscustomobject]@{ Migration = $current; What = $dangers[$pattern]; Sql = $snippet }
                }
            }
        }
        if (-not $named) { $digest[$current]["diğer adım"] = 1 + [int]$digest[$current]["diğer adım"] }
    }
    [pscustomobject]@{ Migrations = $digest; Flagged = $flagged }
}

# ─── Tabs and the status they report ──────────────────────────────────────────

$script:started = @()

# A Windows Terminal tab running $Command. Encoded, so wt never reads a ';' in it as its own separator — and the
# encoded text is how this window finds the tab again to close it.
function Start-Tab {
    param([string]$Title, [string]$Directory, [string]$Command, [string]$TabColor)
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Command))
    $wtArgs = @("-w", "0", "new-tab", "-d", $Directory, "--title", $Title, "--suppressApplicationTitle")
    if ($TabColor) { $wtArgs += @("--tabColor", $TabColor) }
    $wtArgs += @("pwsh", "-NoExit", "-EncodedCommand", $encoded)
    wt @wtArgs
    $script:started += $encoded
}

function Stop-Tabs {
    $tabs = Get-CimInstance Win32_Process -Filter "Name='pwsh.exe'" |
        Where-Object { $commandLine = $_.CommandLine; $script:started | Where-Object { $commandLine -like "*$_*" } }
    foreach ($tab in $tabs) { taskkill /PID $tab.ProcessId /T /F 2>&1 | Out-Null }
    @($tabs).Count
}

function Test-Tunnel {
    try {
        Invoke-WebRequest "https://api.kuyumsmart.com/healthz" -UseBasicParsing -TimeoutSec 5 | Out-Null
        $true
    }
    catch {
        # Any answer from the backend means the tunnel is up; 530 is Cloudflare saying it reaches nothing.
        $code = 0
        if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode }
        $code -gt 0 -and $code -ne 530
    }
}

function Wait-Ready {
    param([object[]]$Parts, [int]$Minutes = 4)
    $start = Get-Date
    $waiting = [System.Collections.ArrayList]@($Parts)
    Write-Step "Açılıyor — her parça hazır olunca burada yazacak…"
    while ($waiting.Count -gt 0 -and ((Get-Date) - $start).TotalMinutes -lt $Minutes) {
        foreach ($part in @($waiting)) {
            if (& $part.Ready) {
                Write-Step "$($part.Name) hazır  $($part.Where)  ($([int]((Get-Date) - $start).TotalSeconds) sn)" -Mark "✓" -Color Green
                $waiting.Remove($part)
            }
        }
        if ($waiting.Count -gt 0) { Start-Sleep -Seconds 2 }
    }
    foreach ($part in $waiting) {
        Write-Step "$($part.Name) $Minutes dakikada açılmadı — '$($part.Tab)' sekmesine bakın." -Mark "✗" -Color Red
    }
}

function Show-Status {
    param([object[]]$Parts)
    foreach ($part in $Parts) {
        if (& $part.Ready) { Write-Step "$($part.Name) çalışıyor  $($part.Where)" -Mark "✓" -Color Green }
        else { Write-Step "$($part.Name) çalışmıyor — '$($part.Tab)' sekmesine bakın." -Mark "✗" -Color Red }
    }
}

# ─── 4 · PROD migrations ──────────────────────────────────────────────────────

function Invoke-ProdMigration {
    # The build writes into the backend's bin, which a running backend holds.
    Assert-PortsFree @($apiPort)
    Write-Host ""
    $migrations = @(Get-ProdMigrations)
    $pending = @($migrations | Where-Object Pending)
    if ($pending.Count -eq 0) {
        Write-Step "PROD veritabanı güncel: uygulanacak migration yok." -Mark "✓" -Color Green
        Write-Host ""
        Exit-Script 0
    }

    Write-Step "Kodda migration'ı yazılmamış model değişikliği var mı bakılıyor…"
    $model = Invoke-ProdEf @("migrations", "has-pending-model-changes")
    if ($model.ExitCode -ne 0) {
        Stop-WithError @("Kodda migration'ı yazılmamış bir model değişikliği var: PROD bu kodla uyuşmaz.",
            "Önce migration'ı ekleyin (dotnet ef migrations add …), sonra tekrar deneyin.")
    }

    # Idempotent from the last applied one: it skips whatever is already there, whatever happens meanwhile.
    $lastApplied = @($migrations | Where-Object { -not $_.Pending } | Select-Object -Last 1)
    $from = if ($lastApplied) { $lastApplied[0].Name } else { "0" }
    $folder = Join-Path ([IO.Path]::GetTempPath()) "KuyumSmart"
    New-Item -ItemType Directory -Force $folder | Out-Null
    $sqlPath = Join-Path $folder "prod-migration-$(Get-Date -Format 'yyyyMMdd-HHmmss').sql"
    $generated = Invoke-ProdEf @("migrations", "script", $from, "--idempotent", "--output", $sqlPath)
    if ($generated.ExitCode -ne 0 -or -not (Test-Path $sqlPath)) {
        $generated.Output | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
        Stop-WithError "Migration SQL'i üretilemedi — yukarıya bakın."
    }
    $digest = Get-MigrationDigest $sqlPath

    Write-Host ""
    Write-BoxTop "PROD'a uygulanacak · $($pending.Count) migration" -Color Yellow
    Write-BoxRow -Border Yellow
    foreach ($migration in $pending) {
        $kinds = $digest.Migrations[$migration.Name]
        $summary = if ($kinds -and $kinds.Count) { ($kinds.Keys | ForEach-Object { "$($kinds[$_]) $_" }) -join " · " } else { "veritabanında değişiklik yok" }
        Write-BoxRow -Border Yellow -Parts "• ", "Yellow", $migration.Name, "White"
        Write-BoxRow -Border Yellow -Parts "  ", "Gray", $summary, "Gray"
    }
    Write-BoxRow -Border Yellow
    if ($digest.Flagged.Count -eq 0) {
        Write-BoxRow -Border Yellow -Parts "✓ ", "Green", "Veri silebilecek adım yok.", "Green"
    }
    else {
        Write-BoxRow -Border Yellow -Parts "⚠ ", "Red", "Veri silebilecek adımlar — bunlara bakın:", "Red"
        foreach ($group in $digest.Flagged | Group-Object Migration, What) {
            $first = $group.Group[0]
            Write-BoxRow -Border Yellow -Parts "  ", "Gray", "$($group.Count) $($first.What) · $($first.Migration)", "Red"
        }
    }
    Write-BoxRow -Border Yellow
    Write-BoxBottom -Color Yellow
    foreach ($danger in $digest.Flagged) { Write-Host "    $($danger.Sql)" -ForegroundColor DarkRed }
    Write-Step "SQL'in tamamı: $sqlPath"
    Write-Step "Yayınla birlikteyse sıra: app_offline.htm → bu adım → yeni dosyalar → app_offline.htm'yi sil"

    $points = @("Önce yedek alınır; alınamazsa hiçbir şey uygulanmaz",
        "PROD veritabanının yapısı değişecek", "Yukarıdaki migration'lar sırayla uygulanır")
    if ($digest.Flagged.Count -gt 0) { $points += "İşaretli adımlar veri siler: geri dönüş yedekten olur" }
    Confirm-Prod "DİKKAT · PROD MIGRATION" $points

    Write-Host ""
    Invoke-ProdBackup
    Write-Step "Uygulanıyor…"
    $update = Invoke-ProdEf @("database", "update")
    $update.Output | Where-Object { $_ -match "Applying migration|No migrations were applied|Done\.|error|fail" -and $_ -notmatch "warning NU\d+" } |
        ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
    if ($update.ExitCode -ne 0) {
        $update.Output | Select-Object -Last 15 | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
        Stop-WithError "Migration uygulanamadı — yukarıya bakın. Uygulananlar geri alınmadı; listeyi yeniden okumak için 4'ü tekrar seçin."
    }

    $left = @(Get-ProdMigrations | Where-Object Pending)
    if ($left.Count -gt 0) { Stop-WithError (@("Uygulandı denildi ama hâlâ eksik görünenler var:") + ($left | ForEach-Object { "  · $($_.Name)" })) }
    Write-Host ""
    Write-Step "PROD veritabanı güncel: $($pending.Count) migration uygulandı." -Mark "✓" -Color Green
    Write-Host ""
    Exit-Script 0
}

# ─── Run ──────────────────────────────────────────────────────────────────────

if (-not $Mode) { $Mode = Read-Mode }
$m = $modes[$Mode]
$Host.UI.RawUI.WindowTitle = "KuyumSmart · $(Get-FullTitle $Mode)"

if ($Mode -eq "Migrate") { Invoke-ProdMigration }

$prod = $Mode -eq "Prod"
Assert-PortsFree @($apiPort, $webPort)
if ($prod) {
    Confirm-Prod "DİKKAT · PROD" @(
        "PROD veritabanı: gerçek müşterilerin verisi",
        "'Gerçek fatura' açık: buradan kesilen fatura gerçektir",
        "Arka plan işleri prod sunucusunda kalır, burada çalışmaz"
    )
    Write-Host ""
    $pending = @(Get-ProdMigrations | Where-Object Pending)
    if ($pending.Count -gt 0) {
        Stop-WithError (@("PROD veritabanında eksik migration var; Production açılışta uygulamaz:") +
            ($pending | ForEach-Object { "  · $($_.Name)" }) + @("Önce menüden 4 ile uyhandeın, sonra tekrar açın."))
    }
    Write-Step "PROD veritabanında eksik migration yok." -Mark "✓" -Color Green
}

if (-not (Test-Path (Join-Path $angularPath "node_modules"))) {
    Write-Step "node_modules yok, npm install çalışıyor…"
    Push-Location $angularPath
    try { npm install } finally { Pop-Location }
}

$backendSetup = @()
if ($WithObservability) {
    Write-Step "Aspire Dashboard açılıyor (http://localhost:18888)…"
    docker compose -f (Join-Path $PSScriptRoot "docker-compose.observability.yml") up -d | Out-Null
    $backendSetup += "`$env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://localhost:4318'"
}

$apiTab = if ($prod) { "WebApi · PROD" } else { "WebApi" }
if ($prod) {
    $backendSetup += $prodEnvironment.Keys | ForEach-Object { "`$env:$_ = '$($prodEnvironment[$_])'" }
    $backendSetup += "Write-Host 'PROD — aşağıda Hosting environment: Production yazmalı' -ForegroundColor Red"
    Start-Tab $apiTab $apiPath (($backendSetup + "dotnet run --no-build --no-launch-profile") -join "`n") "#C42B1C"
}
else {
    Start-Tab $apiTab $apiPath (($backendSetup + "dotnet watch") -join "`n")
}
Start-Sleep -Milliseconds 500

$parts = @(
    [pscustomobject]@{ Name = "Backend"; Where = "http://localhost:$apiPort"; Tab = $apiTab; Ready = { Test-Port $apiPort } },
    [pscustomobject]@{ Name = "Ekran  "; Where = "http://localhost:$webPort"; Tab = "Angular"; Ready = { Test-Port $webPort } }
)
if ($Mode -eq "Phone") {
    Start-Tab "Angular" $angularPath "npm start"
    Start-Sleep -Milliseconds 500
    Start-Tab "Cloudflare Tunnel" $PSScriptRoot "cloudflared tunnel run kuyumsmart"
    $parts += [pscustomobject]@{ Name = "Tünel  "; Where = "https://frontend.kuyumsmart.com"; Tab = "Cloudflare Tunnel"; Ready = { Test-Tunnel } }
}
else {
    Start-Tab "Angular" $angularPath "npm run start:local"
}

$environmentLine = if ($prod) { "Production · PROD veritabanı" } else { "Development · test veritabanı" }
Write-Host ""
Write-BoxTop "KuyumSmart · $(Get-FullTitle $Mode)" -Color $m.Color
Write-BoxRow -Border $m.Color
Write-BoxRow -Border $m.Color -Parts "Ortam     ", "Gray", $environmentLine, $(if ($prod) { "Red" } else { "Cyan" })
Write-BoxRow -Border $m.Color -Parts "Ekran     ", "Gray", "http://localhost:$webPort", "White"
Write-BoxRow -Border $m.Color -Parts "API       ", "Gray", "http://localhost:$apiPort", "White"
if ($Mode -eq "Phone") {
    Write-BoxRow -Border $m.Color -Parts "Telefon   ", "Gray", "https://frontend.kuyumsmart.com", "White"
    Write-BoxRow -Border $m.Color -Parts "Tünel API ", "Gray", "https://api.kuyumsmart.com", "White"
}
if ($WithObservability) {
    Write-BoxRow -Border $m.Color -Parts "Gözlem    ", "Gray", "http://localhost:18888", "White"
}
if ($prod) {
    Write-BoxRow -Border $m.Color
    Write-BoxRow -Border $m.Color -Parts "Kesilen fatura gerçektir. Arka plan işleri prod sunucusunda.", "Yellow"
}
Write-BoxRow -Border $m.Color
Write-BoxBottom -Color $m.Color
Write-Host ""

Wait-Ready $parts

# This window stays: it is where the run is told apart from another, and where it is ended.
Write-Host ""
while ($true) {
    $answer = Read-Host "  K + Enter: hepsini kapat  ·  Enter: durumu yeniden göster"
    if ($null -eq $answer) { break }
    if ($answer.Trim() -ieq "k") {
        $closed = Stop-Tabs
        Write-Step "$closed sekme kapatıldı." -Mark "✓" -Color Green
        break
    }
    Show-Status $parts
}
