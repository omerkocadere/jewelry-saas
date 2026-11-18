<#
.SYNOPSIS
    KuyumSmart's one menu for what is done by hand: run it on this machine (development, development reachable from a
    phone, PRODUCTION), apply the PROD database's missing migrations, build a publish package, and close what a run left
    going. It goes back to the menu after each one; Q quits.

.DESCRIPTION
    1  Development · this machine — the test database (KuyumSmartTest), no tunnel. The frontend talks to
       localhost:5122 straight (`npm start`).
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
    5  Publish package · test site — runs Publish.ps1 -Environment Development in a tab of its own and shows each step
       here (Angular, .NET, the side files); the build's own output stays in the tab. The folder lands on the Desktop
       (KuyumSmart-publish-DEV-yyyyMMdd) and app_offline.htm beside it (one file for both), never inside it. Nothing is
       uploaded. No migration is checked: the test site applies its own when it starts, as Development does.
    6  Publish package · prod — the same with -Environment Production (KuyumSmart-publish-yyyyMMdd). Once the package
       is ready it looks at the PROD database the way 4 does and shows what is missing; applying is one question away:
       answer "e" once app_offline.htm is in the site, then "PROD" and the backup go exactly as in 4. Like 4, it needs
       port 5122 free for that look. Only one publish runs at a time.
       Esc during a build cancels it: the tab's whole process tree ends and the half-made package folder is deleted
       (Publish.ps1 marks a folder .publish-incomplete until the package is whole, so only its own is ever deleted).
       Ctrl+C in this window does the same, so no build is left running unseen.
    7  Cleanup — closes what a run left going: the server on 5122 (with its `dotnet watch`), the one on 4201, the
       tunnel, a publish still running. It finds each by what it does, a port or a script, and never by process name
       alone, so an editor's node or an AI tool's dotnet is not touched; it lists what it found and closes only on "e"
       or a number. The same question is asked wherever a busy port stops a run (1-4, and the migration look in 6).

    Each part opens in its own Windows Terminal tab; the production settings live only in the backend's tab. This
    window stays open: it says which environment is running and when each part is ready, and then goes back to the menu
    (S = status, K = close what it opened; with -Mode it stays until K). Esc while the parts are still opening closes
    them again; so does Ctrl+C.
    A tab ends when this menu closes it: what runs under its shell is ended and the shell, which waits for a flag file
    once its command is over, exits with 0 — Terminal closes only a tab whose process ended normally. A command that ends
    or crashes by itself leaves its tab open, with its output and a note, until then.

.PARAMETER Mode
    Skips the menu: Local, Phone, Prod, Migrate, PublishTest, PublishProd or Cleanup. Prod and Migrate still ask for
    their confirmation.

.PARAMETER WithObservability
    Also brings up the local Aspire Dashboard (docker-compose.observability.yml) and points the backend at it.
#>

param(
    [ValidateSet("Local", "Phone", "Prod", "Migrate", "PublishTest", "PublishProd", "Cleanup")]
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

# The tabs run in pwsh, and this script leans on PowerShell 7 (ConvertFrom-Json -AsHashtable, -SkipHttpErrorCheck).
# Asked here rather than by #Requires, which refuses before a line runs: a double-clicked Windows PowerShell window
# would close without a word. Everything above this line must stay valid in Windows PowerShell 5.1.
if ($PSVersionTable.PSVersion.Major -lt 7) {
    Write-Host "Manage-KuyumSmart.ps1 needs PowerShell 7. Start it from pwsh:  pwsh -File `"$PSCommandPath`"" -ForegroundColor Red
    if ($ownWindow) { Read-Host "Press Enter to close" | Out-Null }
    exit 1
}

# What PRODUCTION on this machine sets — in the backend's tab only (see the header for why each one).
$prodEnvironment = [ordered]@{
    ASPNETCORE_ENVIRONMENT  = "Production"
    ASPNETCORE_URLS         = "http://localhost:$apiPort"
    AllowedHosts            = "*"
    Cors__AllowedOrigins__0 = "http://localhost:$webPort"
    BackgroundWork__Enabled = "false"
}

# Tab colours by role, so the tab strip reads at a glance. Red is for PROD alone.
$tabColors = @{ Backend = "#2B7CD3"; Frontend = "#2E9E5B"; Tunnel = "#E07B00"; Prod = "#C42B1C"; Publish = "#CCA700" }

$modes = [ordered]@{
    Local   = @{ Key = "1"; Group = "Geliştirme"; Title = "sadece bu bilgisayar"; Color = "Cyan"; Detail = "Test veritabanı, tünel yok, frontend → localhost:$apiPort" }
    Phone   = @{ Key = "2"; Group = "Geliştirme"; Title = "telefondan da"; Color = "Cyan"; Detail = "Test veritabanı, Cloudflare tüneli, QR ve telefon testi" }
    Prod    = @{ Key = "3"; Group = "PROD"; Title = "bu bilgisayarda aç"; Color = "Red"; Detail = "PROD veritabanı, gerçek fatura, arka plan işi yok" }
    Migrate = @{ Key = "4"; Group = "PROD"; Title = "migration uygula"; Color = "Red"; Detail = "Eksikleri bulur, ne yaptıklarını özetler, onayla uygular" }
    PublishTest = @{ Key = "5"; Group = "Yayın paketi"; Title = "test sitesi için"; Color = "Yellow"; Publish = "Development"; Detail = "Development, masaüstüne klasör, yükleme elle" }
    PublishProd = @{ Key = "6"; Group = "Yayın paketi"; Title = "prod için"; Color = "Yellow"; Publish = "Production"; Detail = "Production, masaüstüne klasör, yükleme elle" }
    Cleanup = @{ Key = "7"; Group = "Temizlik"; Title = "açık kalanları kapat"; Color = "Magenta"; Detail = "Açık kalan backend, Angular, tünel, yayını bulur ve sorar" }
}

# ─── Drawing ──────────────────────────────────────────────────────────────────

$boxWidth = 72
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

# Text/colour pairs written on the current line, no newline; returns how many characters that was. The one place that
# knows how a pair list is laid out: boxes, report lines and the live line all go through it. A colour may name a
# background too, "Black/Cyan" — that is how a key is drawn (see $keyColor).
function Write-Segments {
    param([string[]]$Parts)
    $length = 0
    for ($i = 0; $i -lt $Parts.Count; $i += 2) {
        $fore, $back = $Parts[$i + 1] -split '/', 2
        if ($back) { Write-Host $Parts[$i] -ForegroundColor $fore -BackgroundColor $back -NoNewline }
        else { Write-Host $Parts[$i] -ForegroundColor $fore -NoNewline }
        $length += $Parts[$i].Length
    }
    $length
}

# A key to press is drawn as a block of its own, so it never runs into the words around it.
$keyColor = "Black/Cyan"

# A question and its answers as a table, one answer per line — two answers as much as five: the key as a block in a column
# of its own, then what it does.
#   Write-Question "Kapatılsın mı?" @(@("E", "Evet, kapat"), @("Enter", "Hayır, vazgeç"))
function Write-Question {
    param([string]$Question, [object[]]$Options)
    $width = ($Options | ForEach-Object { $_[0].Length } | Measure-Object -Maximum).Maximum
    Write-Host ""
    Write-Host "  $Question" -ForegroundColor White
    foreach ($option in $Options) {
        [void](Write-Segments "    ", "Gray", " $($option[0]) ", $keyColor, (" " * ($width - $option[0].Length + 2)), "Gray", $option[1], "Gray")
        Write-Host ""
    }
}

# The line typed after the "›" mark, trimmed; $null when the input has ended. Read-Host adds a colon to a prompt of its
# own (Read-Host docs), so it is given none.
function Read-Answer {
    Write-Host "  › " -ForegroundColor Cyan -NoNewline
    $answer = Read-Host
    if ($null -eq $answer) { return $null }
    $answer.Trim()
}

# Asks Write-Question's question until one of its keys is typed — Enter is the key "Enter" — and returns that key, or
# $null when the input has ended.
function Read-Choice {
    param([string]$Question, [object[]]$Options)
    Write-Question $Question $Options
    while ($true) {
        $answer = Read-Answer
        if ($null -eq $answer) { return $null }
        $typed = if ($answer -eq "") { "Enter" } else { $answer }
        $hit = $Options | Where-Object { $_[0] -ieq $typed } | Select-Object -First 1
        if ($hit) { return $hit[0] }
        Write-Host "  Yukarıdaki tuşlardan birini yazın." -ForegroundColor Yellow
    }
}

# One row of a box, from text/colour pairs: Write-BoxRow -Border Red -Parts "1  ", "White", "PROD", "Red"
function Write-BoxRow {
    param([string]$Border = "DarkGray", [string[]]$Parts = @())
    Write-Host "  │ " -ForegroundColor $Border -NoNewline
    $length = Write-Segments $Parts
    Write-Host (" " * [Math]::Max(0, $boxWidth - 4 - $length)) -NoNewline
    Write-Host " │" -ForegroundColor $Border
}

function Write-Step {
    param([string]$Text, [string]$Mark = "›", [string]$Color = "DarkGray")
    Write-Host "  $Mark " -ForegroundColor $Color -NoNewline
    Write-Host $Text
}

# A report line told apart by role, not by line: text/colour pairs, indented like Write-Step.
# Write-Parts "✓ ", "Green", "Paket hazır", "White", "  0:49", "Cyan"
function Write-Parts {
    param([string[]]$Parts)
    Write-Host "  " -NoNewline
    [void](Write-Segments $Parts)
    Write-Host ""
}

# A label and a path: the folders recede, the last part — the thing to pick up — stands out.
function Write-LabeledPath {
    param([string]$Label, [string]$Path, [string]$LeafColor)
    Write-Parts "    ", "Gray", $Label, "Gray", ((Split-Path $Path -Parent) + "\"), "DarkGray", (Split-Path $Path -Leaf), $LeafColor
}

$script:lastExit = 0
$script:launchParts = $null   # what 1-3 started from the menu, while it runs: the parts S reports on
$script:canCancel = -not [Console]::IsInputRedirected   # Esc can only be read from a keyboard
$clearWords = "clr", "cls", "clear"

# What ends an action and sends control back to the menu loop.
class MenuAbort : System.Exception { }

# Whatever ended — an action done, a refusal, an error — a menu this script shows is asked again: the next choice is one
# number away, so there is no "Enter to close". Run with -Mode, the one run is all there is.
function Exit-Script {
    param([int]$Code)
    $script:lastExit = $Code
    Write-Host ""
    if ($script:menuLoop) { throw [MenuAbort]::new() }
    if ($ownWindow) { Read-Host "  Kapatmak için Enter" | Out-Null }
    exit $Code
}

function Stop-WithError {
    param([string[]]$Lines)
    Write-Host ""
    foreach ($line in $Lines) { Write-Host "  $line" -ForegroundColor Red }
    Exit-Script 1
}

function Get-FullTitle { param([string]$Name) "$($modes[$Name].Group): $($modes[$Name].Title)" }

# Output that is piped or redirected has no screen to clear.
function Clear-Screen { try { Clear-Host } catch { } }

# ─── Menu and confirmation ────────────────────────────────────────────────────

function Show-Menu {
    Write-Host ""
    Write-BoxTop "KuyumSmart — ne yapılsın?"
    $group = $null
    foreach ($name in $modes.Keys) {
        $m = $modes[$name]
        if ($m.Group -ne $group) {
            $group = $m.Group
            Write-BoxRow
            Write-BoxRow -Parts $group.ToUpper($turkish), $(if ($m.Color -eq "Red") { "Red" } else { "White" })
        }
        Write-BoxRow -Parts "  ", "Gray", " $($m.Key) ", $keyColor, "  ", "Gray", ($m.Title.Substring(0, 1).ToUpper($turkish) + $m.Title.Substring(1)), $m.Color
        Write-BoxRow -Parts "       ", "Gray", $m.Detail, "DarkGray"
    }
    Write-BoxRow
    Write-BoxBottom
}

# The mode chosen, or $null for Q. The first time the menu is drawn and Enter means 1; asked again after an action it is
# not drawn over the result above it — M (or Enter) draws it — and Enter starts nothing. S (status of what 1-3 started)
# and K (close the tabs this window opened) are answered here, and offered only while there is something to show or close.
# The keys it answers to right now are listed above every prompt.
function Read-Mode {
    param([switch]$Again)
    if (-not $Again) { Show-Menu }
    while ($true) {
        $keys = @(, @("1-$($modes.Count)", "Menüdeki işlemlerden biri"))
        if (-not $Again) { $keys += , @("Enter", "1'i aç") }
        if ($script:launchParts) { $keys += , @("S", "Açılanlar çalışıyor mu, bak") }
        if ($script:started.Count -gt 0) { $keys += , @("K", "Açılan sekmeleri kapat") }
        if ($Again) { $keys += , @("M", "Menüyü yeniden göster") }
        $keys += @(@("C", "Ekranı temizle"), @("Q", "Çık"))
        Write-Question "Ne yapılsın?" $keys
        $answer = Read-Answer
        if ($null -eq $answer) { if ($Again) { return $null } else { exit 1 } }
        if ($answer -ieq "q") { return $null }
        # C (or clr / cls / clear): a clean screen with the menu on it.
        if ($answer -ieq "c" -or $answer -in $clearWords) { Clear-Screen; Show-Menu; continue }
        if ($script:launchParts -and $answer -in "s", "durum") { Show-Status $script:launchParts; Write-Host ""; continue }
        if ($script:started.Count -gt 0 -and $answer -in "k", "kapat") { Close-Started; Write-Host ""; continue }
        if ($Again -and ($answer -eq "" -or $answer -in "m", "menu", "menü")) { Show-Menu; continue }
        if ($answer -eq "") { $answer = "1" }
        $chosen = $modes.Keys | Where-Object { $modes[$_].Key -eq $answer }
        if ($chosen) { return $chosen }
        Write-Host "  Yukarıdaki tuşlardan birini yazın." -ForegroundColor Yellow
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

    Write-Host "  Devam etmek için PROD yazın. Vazgeçmek için Enter." -ForegroundColor White
    if ((Read-Answer) -cne "PROD") {
        Write-Host ""
        Write-Host "  İptal edildi." -ForegroundColor Yellow
        Exit-Script 1
    }
}

# ─── Ports, leftovers ─────────────────────────────────────────────────────────

# The listener table straight from .NET: the Get-NetTCPConnection cmdlet answers the same question through CIM, slower, and
# this one runs every second while a launch waits.
function Test-Port {
    param([int]$Port)
    [bool]([System.Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() | Where-Object Port -eq $Port)
}

# Polls $Condition every 200 ms until it holds or $Seconds pass; says whether it held.
function Wait-Until {
    param([scriptblock]$Condition, [double]$Seconds = 5)
    $deadline = (Get-Date).AddSeconds($Seconds)
    while (-not (& $Condition)) {
        if ((Get-Date) -ge $deadline) { return $false }
        Start-Sleep -Milliseconds 200
    }
    $true
}

# This script's folder under the temp directory — tab flags, status files, ready times, migration SQL — made on first use.
function Get-WorkFolder {
    $folder = Join-Path ([IO.Path]::GetTempPath()) "KuyumSmart"
    New-Item -ItemType Directory -Force $folder | Out-Null
    $folder
}

function Format-Age {
    param([datetime]$Since)
    $span = (Get-Date) - $Since
    if ($span.TotalHours -ge 1) { "{0} sa {1} dk" -f [int][Math]::Floor($span.TotalHours), $span.Minutes }
    elseif ($span.TotalMinutes -ge 1) { "{0} dk" -f [int][Math]::Floor($span.TotalMinutes) }
    else { "{0} sn" -f [int]$span.TotalSeconds }
}

# What this project leaves running, found by what each process does — the port it holds, the script it runs — and never
# by name alone: a node or a dotnet may be an editor's or an AI tool's (the Angular CLI's `ng.js mcp` is one). Each item
# is the top of its own process tree; Port is set for a server found by its port.
function Get-Leftovers {
    $processes = @{}
    foreach ($p in Get-CimInstance Win32_Process) { $processes[[int]$p.ProcessId] = $p }
    $repo = $PSScriptRoot.TrimEnd('\')

    # What each shell was told to run (an encoded command decoded) and, for the tabs this script opens, the flag file that
    # closes them (see Start-Tab).
    $commands = @{}
    $tabs = @{}
    foreach ($p in $processes.Values) {
        if ($p.Name -notin "pwsh.exe", "powershell.exe") { continue }
        $commands[[int]$p.ProcessId] = Get-ShellCommandText $p.CommandLine
        $flag = Get-TabFlag $commands[[int]$p.ProcessId]
        if ($flag) { $tabs[[int]$p.ProcessId] = $flag }
    }

    $roots = @{}
    $add = {
        param($Process, [string]$What, $Port)
        $id = [int]$Process.ProcessId
        # Found twice — by its port and by its script — it stays the port's entry: only that one says which port it holds.
        if ($roots.ContainsKey($id) -and $roots[$id].Port) { return }
        $age = if ($Process.CreationDate) { Format-Age $Process.CreationDate } else { "" }
        # Inside one of this script's tabs it is closed through that tab, so the tab goes with it (see Stop-Leftovers).
        $shell = Get-AncestorIds $processes $id | Where-Object { $tabs.ContainsKey($_) } | Select-Object -First 1
        $flag = if ($shell) { $tabs[$shell] }
        $roots[$id] = [pscustomobject]@{ Pid = $id; What = $What; Port = $Port; Age = $age; Shell = $shell; Flag = $flag }
    }

    # A server on a port this project uses. A `dotnet watch` above it goes with it, or it would start the server again.
    $listeners = @(Get-NetTCPConnection -LocalPort $apiPort, $webPort -State Listen -ErrorAction SilentlyContinue)
    foreach ($server in @(@{ Port = $apiPort; What = "Backend" }, @{ Port = $webPort; What = "Angular" })) {
        $listener = $listeners | Where-Object LocalPort -eq $server.Port | Select-Object -First 1
        $owner = if ($listener) { $processes[[int]$listener.OwningProcess] }
        if (-not $owner) { continue }
        $root = $owner
        foreach ($id in @(Get-AncestorIds $processes $owner.ProcessId | Select-Object -Skip 1 -First 4)) {
            $parent = $processes[$id]
            if ($parent.Name -eq "dotnet.exe" -and $parent.CommandLine -match '\b(watch|run|exec)\b') { $root = $parent } else { break }
        }
        $how = if ($root.ProcessId -ne $owner.ProcessId) { "dotnet watch" } else { $owner.Name -replace '\.exe$', '' }
        & $add $root "$($server.What) ($how)" $server.Port
    }

    foreach ($p in $processes.Values) {
        $line = "$($p.CommandLine)"
        # A publish: its tab (the script is inside the encoded command) or a run from a terminal.
        if ($p.Name -in "pwsh.exe", "powershell.exe") {
            # This repo's Publish.ps1 by its full path — not any shell that merely mentions the name.
            if ($commands[[int]$p.ProcessId].Replace('/', '\') -match [regex]::Escape("$repo\Publish.ps1")) { & $add $p "Yayın paketi" $null }
        }
        elseif ($p.Name -eq "cloudflared.exe" -and $line -match 'tunnel\s+run\s+kuyumsmart') { & $add $p "Cloudflare tüneli" $null }
        # npm's shim quotes the script path: `node "…\ng.js" serve`.
        elseif ($p.Name -eq "node.exe" -and $line -match 'ng\.js"?\s+(serve|build)' -and $line -notmatch 'mcp' -and
            $line.Replace('/', '\').IndexOf($repo, [StringComparison]::OrdinalIgnoreCase) -ge 0) { & $add $p "Angular derlemesi" $null }
        # Publish.ps1's own `dotnet publish` (its exact flags). A process's folder is not known here, so a publish of
        # some other checkout cannot be told apart by its path; the flags at least keep a hand-typed one out.
        elseif ($p.Name -eq "dotnet.exe" -and $line.Replace('/', '\') -match 'publish\s+src\\backend\\Api' -and $line -match '--runtime\s+win-x64') { & $add $p "dotnet publish" $null }
    }

    # Never this window or what hosts it; and what sits under another found item goes with that one.
    $own = @(Get-AncestorIds $processes $PID)
    foreach ($id in @($roots.Keys)) {
        $above = @(Get-AncestorIds $processes $id | Select-Object -Skip 1)
        if ($id -in $own -or @($above | Where-Object { $roots.ContainsKey($_) }).Count -gt 0) { $roots.Remove($id) }
    }
    @($roots.Values | Sort-Object Pid)
}

# The ids from a process up to the top of its tree, itself first. Bounded: a process id can be reused, so a loop is possible.
function Get-AncestorIds {
    param([hashtable]$Processes, [int]$Id)
    $ids = [System.Collections.Generic.List[int]]::new()
    while ($Id -and $Processes.ContainsKey($Id) -and -not $ids.Contains($Id) -and $ids.Count -lt 25) {
        $ids.Add($Id)
        $Id = [int]$Processes[$Id].ParentProcessId
    }
    $ids
}

# Processes and everything under them (npm → node, dotnet watch → dotnet): taskkill /T, which "ends the specified
# process and any child processes started by it" (taskkill docs); several /PID in one call end them in one go. Not
# Process.Kill($true): on a pwsh → npm → cmd → node tree, the shape of an `npm start` tab, it left the last node running
# (an `ng serve` that kept port 4201) — found when K closed a tab and the dev server stayed up. One that is already gone is
# not an error; the callers that care look again afterwards.
function Stop-ProcessTree {
    param([int[]]$ProcessId)
    if (-not $ProcessId) { return }
    $targets = foreach ($id in $ProcessId) { "/PID"; $id }
    taskkill @targets /T /F 2>&1 | Out-Null
}

# Closes what Get-Leftovers found: a server inside one of this script's tabs through its tab, so the tab goes with it
# instead of staying open on a note nobody can act on (see Close-Shells); the rest by process tree.
function Stop-Leftovers {
    param([object[]]$Items)
    $inTabs = @($Items | Where-Object Shell | Group-Object Shell |
        ForEach-Object { [pscustomobject]@{ ProcessId = [int]$_.Name; Flag = $_.Group[0].Flag } })
    Close-Shells $inTabs
    Stop-ProcessTree @($Items | Where-Object { -not $_.Shell } | ForEach-Object { $_.Pid })
}

# Gets the ports free, or says why not. What holds one is named and closing it is one answer away — never on its own,
# since it may be work in progress. A server already on a port would make the new one fail in its tab, out of sight —
# or, for a build, lock its files. Says whether they are free. $For says what needs them, $No what "no" means there.
function Request-FreePorts {
    param([int[]]$Ports, [string]$For = "Devam etmek", [string]$No = "Hayır, vazgeç")
    while ($true) {
        if (-not ($Ports | Where-Object { Test-Port $_ })) { return $true }
        $busy = @(Get-Leftovers | Where-Object { $_.Port -in $Ports })
        if ($busy.Count -eq 0) { return $true }
        Write-Host ""
        foreach ($item in $busy) {
            Write-Parts "! ", "Yellow", "Port $($item.Port) dolu: ", "White", $item.What, "Yellow", " çalışıyor", "White", "   ($($item.Age) önce açıldı, PID $($item.Pid))", "DarkGray"
        }
        $answer = Read-Choice "$For için bunun kapanması gerekiyor. Kapatılsın mı?" @(
            @("E", "Evet, kapat"),
            @("Enter", $No))
        if ($answer -ne "E") { return $false }
        Stop-Leftovers $busy
        [void](Wait-Until { -not ($Ports | Where-Object { Test-Port $_ }) })
    }
}

function Assert-PortsFree {
    param([int[]]$Ports)
    if (-not (Request-FreePorts $Ports)) {
        Stop-WithError "Vazgeçildi: port boş değil. Açık kalanların hepsini menüden 7 bulup kapatır."
    }
}

# 7 — what a run left going: shown, and closed on request.
function Invoke-Cleanup {
    Write-Host ""
    Write-Step "Açık kalanlar aranıyor…"
    $found = @(Get-Leftovers)
    if ($found.Count -eq 0) {
        Write-Parts "✓ ", "Green", "Açık kalan yok", "Green", ": backend, Angular, tünel ve yayın kapalı.", "White"
        Exit-Script 0
    }
    Write-Host ""
    Write-Host "  Açık kalanlar:" -ForegroundColor White
    for ($i = 0; $i -lt $found.Count; $i++) {
        $item = $found[$i]
        $port = if ($item.Port) { "port $($item.Port)" } else { "" }
        Write-Parts "  ", "Gray", " $($i + 1) ", $keyColor, "  $($item.What.PadRight(30))", "White", $port.PadRight(12), "Yellow", "$($item.Age) önce açıldı, PID $($item.Pid)", "DarkGray"
    }
    $example = if ($found.Count -gt 1) { "1,2" } else { "1" }
    Write-Question "Hangileri kapatılsın?" @(
        @("E", "Hepsi"),
        @($example, "Yalnız yazdığınız numaralar"),
        @("Enter", "Hiçbiri"))
    $chosen = $null
    while ($null -eq $chosen) {
        $answer = Read-Answer
        if ($null -eq $answer -or $answer -eq "") { $chosen = @() }
        elseif ($answer -ieq "e") { $chosen = $found }
        elseif ($answer -match '^\d{1,4}([,\s]+\d{1,4})*$') {   # four digits: [int] must not overflow
            $numbers = @($answer -split '[,\s]+' | ForEach-Object { [int]$_ } | Sort-Object -Unique)
            $chosen = @($numbers | Where-Object { $_ -ge 1 -and $_ -le $found.Count } | ForEach-Object { $found[$_ - 1] })
            if ($chosen.Count -eq 0) { $chosen = $null }
        }
        if ($null -eq $chosen) { Write-Host "  E, Enter ya da listedeki numaralardan birini yazın." -ForegroundColor Yellow }
    }
    Write-Host ""
    if ($chosen.Count -eq 0) {
        Write-Step "Hiçbir şey kapatılmadı."
        Exit-Script 0
    }
    Stop-Leftovers $chosen
    [void](Wait-Until { -not ($chosen | Where-Object { Get-Process -Id $_.Pid -ErrorAction SilentlyContinue }) })
    $alive = @($chosen | Where-Object { Get-Process -Id $_.Pid -ErrorAction SilentlyContinue })
    if ($alive.Count -lt $chosen.Count) {
        Write-Parts "✓ ", "Green", "Kapatıldı", "Green", ": ", "White", "$($chosen.Count - $alive.Count)", "Cyan", " süreç ağacı.", "White"
    }
    foreach ($item in $alive) { Write-Parts "✗ ", "Red", "Kapanmadı: ", "Red", "$($item.What)  PID $($item.Pid)", "White" }
    Remove-ClosedTabs
    Exit-Script $(if ($alive.Count -gt 0) { 1 } else { 0 })
}

# What this window opened and 7 (or the user) has since closed is no longer its to show or close: S and K go by these.
function Remove-ClosedTabs {
    $commandLines = @(Get-CimInstance Win32_Process -Filter "Name='pwsh.exe'" | ForEach-Object { $_.CommandLine } | Where-Object { $_ })
    $script:started = @($script:started | Where-Object { $encoded = $_; $commandLines | Where-Object { $_.Contains($encoded) } })
    if ($script:started.Count -eq 0) { $script:launchParts = $null }
}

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
    try { $answer = Invoke-RestMethod $uri -TimeoutSec 900 }
    catch { Stop-WithError @("Yedek alınamadı, migration uygulanmadı:", $_.Exception.Message) }
    if ($answer.success -ne $true) {
        Stop-WithError @("Yedek alınamadı, migration uygulanmadı. Endpoint'in cevabı:", "$($answer.message) $($answer.error)".Trim())
    }
    Write-Step "Yedek alındı — cevap: $($answer.message)" -Mark "✓" -Color Green
}

# `dotnet ef` against the PROD database: the production settings for this one call, put back afterwards. The first
# call of a menu action builds; the rest of that action reuses the build ($script:built is cleared before each action,
# so code edited in between is built again).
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
    $migrations = @(foreach ($line in $listed.Output) {
            if ($line -match '^\s*(\d{14}_\S+)(\s+\(Pending\))?\s*$') {
                [pscustomobject]@{ Name = $Matches[1]; Pending = [bool]$Matches[2] }
            }
        })
    # This build always has migrations: a list with none in it was not understood, and "nothing is pending" would be a lie.
    if ($migrations.Count -eq 0) {
        $listed.Output | Where-Object { $_ -notmatch "warning NU\d+" } | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
        Stop-WithError "Migration listesinde hiç migration okunamadı — yukarıya bakın; PROD'un güncel olduğu söylenemez."
    }
    $migrations
}

# What each migration in an EF script does, in a phrase, and every step that can lose data — so nobody has to read
# the SQL unless a step is flagged. An idempotent script puts each step of a migration under that migration's id, in a
# block that opens with a line `BEGIN` and closes with a line `END;`, both at column 0. EF indents the step's own SQL,
# so a BEGIN or END the step carries — a block of its own, or a line inside an EXEC('…') string — never ends the step's
# block. A block nothing here names is still counted, as "diğer adım". A script that ends inside a block was not
# understood and is refused, never summarised in part: what a partial digest leaves out is what nobody reviewed. So is
# a migration the script names with no block under it: every migration has one at least, the row that records it.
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
    $blocks = @{}
    $flagged = @()
    $current = $null
    $block = $null
    foreach ($line in Get-Content $SqlPath -Encoding UTF8) {
        if ($null -eq $block) {
            if ($line -match "\[MigrationId\] = N'(\d{14}_[^']+)'") {
                $current = $Matches[1]
                if (-not $digest.Contains($current)) { $digest[$current] = [ordered]@{} }
            }
            elseif ($line -ceq "BEGIN") { $block = [System.Collections.Generic.List[string]]::new() }
            continue
        }
        if ($line -cne "END;") { $block.Add($line); continue }

        # The block's end: counted for its migration, though the migration's own bookkeeping row says nothing about it.
        $lines = $block
        $block = $null
        if ($current) { $blocks[$current] = 1 + [int]$blocks[$current] }
        if (-not $current -or ($lines -join "`n") -match '__EFMigrationsHistory') { continue }
        $named = $false
        # A procedure's body runs when it is called, not when the migration is applied: the step is a procedure, and
        # only the dangers read its body — a procedure that deletes is worth a look all the same.
        $procedure = ($lines -join "`n") -match '\bCREATE\s+(OR\s+ALTER\s+)?PROCEDURE\b'
        if ($procedure) { $digest[$current]["prosedür"] = 1 + [int]$digest[$current]["prosedür"]; $named = $true }
        foreach ($blockLine in $lines) {
            if (-not $procedure) {
                foreach ($pattern in $kinds.Keys) {
                    if ($blockLine -match $pattern) { $digest[$current][$kinds[$pattern]] = 1 + [int]$digest[$current][$kinds[$pattern]]; $named = $true }
                }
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
    if ($null -ne $block) {
        Stop-WithError @("Migration SQL'i anlaşılamadı: bir adımın bloğu kapanmadan dosya bitti — $SqlPath",
            "Gözden geçirilemeyen bir adım uygulanmaz; hiçbir şey değişmedi.")
    }
    $stepless = @($digest.Keys | Where-Object { -not $blocks[$_] })
    if ($stepless.Count -gt 0) {
        Stop-WithError (@("Migration SQL'i anlaşılamadı: şu migration'ların altında hiç adım bulunamadı — $SqlPath") +
            ($stepless | ForEach-Object { "  • $_" }) + @("Gözden geçirilemeyen bir adım uygulanmaz; hiçbir şey değişmedi."))
    }
    [pscustomobject]@{ Migrations = $digest; Flagged = $flagged }
}

# ─── Tabs and the status they report ──────────────────────────────────────────

$script:started = @()   # the encoded commands of the tabs this window opened and has not closed

# Windows Terminal puts a new tab in front of the one that opened it and has no "open in the background". So this
# window's own tab is found once, through UI Automation, by a title nothing else has, and each new tab is followed by
# a `focus-tab` back to it (see Start-Tab) — which keeps this window where the user is. Anywhere it cannot be found
# (another terminal, no UI Automation) nothing happens at all.
$script:homeTab = $null
$script:homeWindow = $null
$script:tabCondition = $null
$script:homeTried = $false

function Initialize-HomeTab {
    if ($script:homeTried) { return }
    $script:homeTried = $true
    # Not $env:WT_SESSION: a script opened by double-click is handed to Terminal by Windows, which cannot add that
    # variable to a process that is already running — it is empty there, set only in a tab Terminal started itself.
    # Terminal's own process is the test.
    if (-not (Get-Process WindowsTerminal -ErrorAction SilentlyContinue)) { return }
    $previousTitle = $Host.UI.RawUI.WindowTitle
    try {
        Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes -ErrorAction Stop
        $element = [System.Windows.Automation.AutomationElement]
        $scope = [System.Windows.Automation.TreeScope]
        $unique = "KuyumSmart-" + [guid]::NewGuid().ToString("N")
        $Host.UI.RawUI.WindowTitle = $unique
        $script:tabCondition = [System.Windows.Automation.PropertyCondition]::new($element::ControlTypeProperty, [System.Windows.Automation.ControlType]::TabItem)
        $named = [System.Windows.Automation.AndCondition]::new($script:tabCondition, [System.Windows.Automation.PropertyCondition]::new($element::NameProperty, $unique))
        $windows = [System.Windows.Automation.PropertyCondition]::new($element::ClassNameProperty, "CASCADIA_HOSTING_WINDOW_CLASS")
        for ($try = 0; $try -lt 8 -and -not $script:homeTab; $try++) {
            Start-Sleep -Milliseconds 150
            foreach ($window in $element::RootElement.FindAll($scope::Children, $windows)) {
                $hit = $window.FindFirst($scope::Descendants, $named)
                if ($hit) { $script:homeTab = $hit; $script:homeWindow = $window; break }
            }
        }
    }
    catch { $script:homeTab = $null }
    finally { $Host.UI.RawUI.WindowTitle = $previousTitle }
}

# This window's tab index right now, or -1: tabs may have been closed or moved since it was found. Windows Terminal has
# no way to ask its own index, which is the only thing UI Automation is used for here.
function Get-HomeTabIndex {
    if (-not $script:homeTab) { return -1 }
    try {
        $tabs = $script:homeWindow.FindAll([System.Windows.Automation.TreeScope]::Descendants, $script:tabCondition)
        for ($i = 0; $i -lt $tabs.Count; $i++) {
            if ([System.Windows.Automation.Automation]::Compare($tabs[$i], $script:homeTab)) { return $i }
        }
    }
    catch { }
    -1
}

# What a shell was told to run: its command line with an encoded command decoded.
function Get-ShellCommandText {
    param([string]$CommandLine)
    $text = "$CommandLine"
    if ($text -match '-EncodedCommand\s+(\S+)') {
        try { $text += " " + [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($Matches[1])) } catch { }
    }
    $text
}

# The flag file a tab's shell waits for (Start-Tab appends the wait to every tab's command), read back out of what it
# was told to run — or nothing when the shell is not one of this script's tabs. The flag file is the mark of a tab, so
# a tab can be found and closed by a later run of this script too (see Get-Leftovers).
function Get-TabFlag {
    param([string]$CommandText)
    # Start-Tab doubles a quote inside the path (a user name like O'Brien), so a doubled quote is part of the match.
    if ($CommandText -match "-LiteralPath '((?:[^']|'')*tab-close-[0-9a-f]{32}\.flag)'") { $Matches[1].Replace("''", "'") }
}

# A Windows Terminal tab running $Command; returns its encoded command, which names the tab to Stop-Tabs. Encoded, so wt
# never reads a ';' in it as its own separator. After the command the shell waits for a flag file and then exits with 0
# (see Close-Shells for why): a command that ends or crashes by itself leaves the tab open with its output and a one-line
# note, until this window closes it.
function Start-Tab {
    param([string]$Title, [string]$Directory, [string]$Command, [string]$TabColor)
    Initialize-HomeTab
    $flag = Join-Path (Get-WorkFolder) "tab-close-$([guid]::NewGuid().ToString('N')).flag"
    $quoted = $flag.Replace("'", "''")
    $Command += "`nif (-not (Test-Path -LiteralPath '$quoted')) { Write-Host ''; Write-Host '[bitti — bu sekme menüdeki K ile kapanır; Ctrl+C ile kendin kullanabilirsin]' -ForegroundColor DarkGray }" +
        "`nwhile (-not (Test-Path -LiteralPath '$quoted')) { Start-Sleep -Milliseconds 500 }" +
        "`nexit 0"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Command))
    # -w 0 is "the most recently used window" (wt docs): this one, since the key that started this was just pressed here.
    # Windows Terminal gives a process no handle for its own window, so there is nothing better to target; with two
    # windows and the other used in between, the tabs open there.
    $wtArgs = @("-w", "0", "new-tab", "-d", $Directory, "--title", $Title, "--suppressApplicationTitle")
    if ($TabColor) { $wtArgs += @("--tabColor", $TabColor) }
    $wtArgs += @("pwsh", "-NoExit", "-EncodedCommand", $encoded)
    # The new tab takes the focus. wt's own `focus-tab -t N`, in the same command line (`wt new-tab … ; focus-tab -t 1` in
    # the command-line-arguments docs), puts it back on this window's tab: Terminal does both in order, with nothing to
    # wait for. Where the index is unknown the new tab simply keeps the focus.
    $homeIndex = Get-HomeTabIndex
    if ($homeIndex -ge 0) { $wtArgs += @(";", "focus-tab", "-t", "$homeIndex") }
    wt @wtArgs
    $script:started += $encoded
    $encoded
}

# The shells of the tabs started with these commands, as { ProcessId, Flag }. A tab Terminal has not got to yet has no
# shell: with -Await, which the callers that close a just-opened tab pass, a missing one is looked for again for up to
# 3 seconds.
function Find-TabShells {
    param([string[]]$Encoded, [switch]$Await)
    # Nothing to look for finds nothing.
    $Encoded = @($Encoded | Where-Object { $_ })
    if ($Encoded.Count -eq 0) { return }
    $deadline = (Get-Date).AddSeconds(3)
    while ($true) {
        $found = @(Get-CimInstance Win32_Process -Filter "Name='pwsh.exe'" | ForEach-Object {
            $commandLine = $_.CommandLine
            if ($commandLine -and ($Encoded | Where-Object { $commandLine.Contains($_) })) {
                [pscustomobject]@{ ProcessId = [int]$_.ProcessId; Flag = Get-TabFlag (Get-ShellCommandText $commandLine) }
            }
        })
        if ($found.Count -ge $Encoded.Count -or -not $Await -or (Get-Date) -ge $deadline) { return $found }
        Start-Sleep -Milliseconds 250
    }
}

# Closes tab shells ({ ProcessId, Flag }) the way Terminal wants. A shell killed from outside leaves its tab open with a
# non-zero exit code and a notice (`closeOnExit` "graceful", Windows Terminal profile docs). So what runs under each shell
# is ended, its flag file is laid, and the shell, which is waiting for that file (Start-Tab), exits with 0 by itself and
# Terminal closes the tab. A shell still there after a few seconds is ended too.
function Close-Shells {
    param([object[]]$Shells)
    $Shells = @($Shells)
    if ($Shells.Count -eq 0) { return }
    # A flag that cannot be laid leaves nothing to wait for: that shell is ended below.
    $waiting = @($Shells | Where-Object { try { [IO.File]::WriteAllText($_.Flag, ""); $true } catch { $false } })
    # What runs under the shells is ended twice: a shell closed right after it opened has not started its command at the
    # first look, and the command would keep the shell from ever seeing the flag.
    foreach ($seconds in 1.5, 3.5) {
        $everything = Get-CimInstance Win32_Process
        $below = foreach ($shell in $Shells) {
            $id = $shell.ProcessId
            $everything | Where-Object { $_.ParentProcessId -eq $id -and $_.Name -notin "conhost.exe", "OpenConsole.exe" } | ForEach-Object { $_.ProcessId }
        }
        Stop-ProcessTree @($below)
        if (Wait-Until { -not ($waiting | Where-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }) } -Seconds $seconds) { break }
    }
    Stop-ProcessTree @($Shells | Where-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue } | ForEach-Object { $_.ProcessId })
    foreach ($shell in $waiting) { Remove-Item -LiteralPath $shell.Flag -ErrorAction SilentlyContinue }
}

# Closes the tabs this window started — or only the given ones — and returns how many it found. -Await is for a tab opened
# a moment ago (see Find-TabShells).
function Stop-Tabs {
    param([string[]]$Encoded = $script:started, [switch]$Await)
    $shells = @(Find-TabShells $Encoded -Await:$Await)
    Close-Shells $shells
    $script:started = @($script:started | Where-Object { $_ -notin $Encoded })
    $shells.Count
}

# K: closes every tab this window opened.
function Close-Started {
    $closed = Stop-Tabs
    Write-Step "$closed sekme kapatıldı." -Mark "✓" -Color Green
    $script:launchParts = $null
}

function Test-Tunnel {
    # Any answer from the backend means the tunnel is up; 530 is Cloudflare saying it reaches nothing. No answer at all
    # throws.
    try { (Invoke-WebRequest "https://api.kuyumsmart.com/healthz" -SkipHttpErrorCheck -TimeoutSec 5).StatusCode -ne 530 }
    catch { $false }
}

# How long each part took to answer the last time it did, per mode ("Local|Backend" → seconds): the wait shows it as the
# time to expect. Kept in the temp folder; a missing or unreadable file just means no estimate.
function Get-ReadyTimes {
    $file = Join-Path (Get-WorkFolder) "ready-times.json"
    try { $times = Get-Content $file -Raw -ErrorAction Stop | ConvertFrom-Json -AsHashtable } catch { $times = $null }
    if ($times -is [hashtable]) { $times } else { @{} }
}

function Save-ReadyTimes {
    param([hashtable]$Times)
    try { $Times | ConvertTo-Json | Set-Content (Join-Path (Get-WorkFolder) "ready-times.json") -Encoding utf8 }
    catch { }
}

# Waits for every part to answer, with a line that counts the time and a permanent line for each part as it comes up.
# Returns $true when Esc ended the wait, $false otherwise.
function Wait-Ready {
    param([object[]]$Parts, [string]$Mode)
    $limitMinutes = 4
    $start = Get-Date
    $waiting = [System.Collections.ArrayList]@($Parts)
    $times = Get-ReadyTimes
    $hint = if ($script:canCancel) { @("   ", "Gray", " Esc ", $keyColor, " iptal", "DarkGray") } else { @() }
    $live = $false
    while ($true) {
        foreach ($part in @($waiting)) {
            if (& $part.Ready) {
                if ($live) { Clear-LiveLine; $live = $false }
                $took = (Get-Date) - $start
                Write-Parts "✓ ", "Green", "$($part.Name) hazır", "White", "  $($part.Where)", "DarkGray", "  $(Format-Took $took)", "Cyan"
                $times["$Mode|$($part.Name)"] = [int]$took.TotalSeconds
                Save-ReadyTimes $times
                $waiting.Remove($part)
            }
        }
        if ($waiting.Count -eq 0 -or ((Get-Date) - $start).TotalMinutes -ge $limitMinutes) { break }
        # The estimate is the slowest of the parts still to come, as they took last time.
        $expected = ($waiting | ForEach-Object { $times["$Mode|$($_.Name)"] } | Where-Object { $_ } | Measure-Object -Maximum).Maximum
        $line = @("› ", "Yellow", "$(($waiting | ForEach-Object { $_.Name }) -join ', ') bekleniyor", "White", "  $(Format-Took ((Get-Date) - $start))", "Yellow")
        if ($expected) { $line += " / ~$(Format-Took ([TimeSpan]::FromSeconds($expected)))", "DarkGray" }
        Write-LiveLine ($line + $hint)
        $live = $true
        if (Wait-Tick) { Clear-LiveLine; return $true }
    }
    if ($live) { Clear-LiveLine }
    foreach ($part in $waiting) {
        Write-Step "$($part.Name) $limitMinutes dakikada açılmadı — '$($part.Tab)' sekmesine bakın." -Mark "✗" -Color Red
    }
    $false
}

function Show-Status {
    param([object[]]$Parts)
    foreach ($part in $Parts) {
        $name = $part.Name.PadRight(8)
        if (& $part.Ready) { Write-Step "$name çalışıyor  $($part.Where)" -Mark "✓" -Color Green }
        else { Write-Step "$name çalışmıyor — '$($part.Tab)' sekmesine bakın." -Mark "✗" -Color Red }
    }
}

# ─── 4 · PROD migrations ──────────────────────────────────────────────────────

# What PROD lacks, shown: each pending migration in a phrase and every step that can lose data. Nothing is changed.
# Returns what Invoke-ProdMigrationApply takes — or $null, after saying so, when PROD has nothing pending.
function Show-ProdMigrationPlan {
    Write-Host ""
    $migrations = @(Get-ProdMigrations)
    $pending = @($migrations | Where-Object Pending)
    if ($pending.Count -eq 0) {
        Write-Parts "✓ ", "Green", "PROD veritabanı güncel", "Green", ": uygulanacak migration yok.", "White"
        return $null
    }

    Write-Step "Kodda migration'ı yazılmamış model değişikliği var mı bakılıyor…"
    $model = Invoke-ProdEf @("migrations", "has-pending-model-changes")
    if ($model.ExitCode -ne 0) {
        Stop-WithError @("Kodda migration'ı yazılmamış bir model değişikliği var: PROD bu kodla uyuşmaz.",
            "Önce migration'ı ekleyin (dotnet ef migrations add …), sonra tekrar deneyin.")
    }

    # Idempotent, from the migration just before the FIRST pending one — not from the newest applied one: `database update`
    # applies every pending migration, and one merged later with an older id than what PROD already has would otherwise
    # be left out of the script and never reviewed. The idempotent script skips whatever is already there.
    $firstPending = [array]::IndexOf(@($migrations.Name), $pending[0].Name)
    $from = if ($firstPending -gt 0) { $migrations[$firstPending - 1].Name } else { "0" }
    $sqlPath = Join-Path (Get-WorkFolder) "prod-migration-$(Get-Date -Format 'yyyyMMdd-HHmmss').sql"
    $generated = Invoke-ProdEf @("migrations", "script", $from, "--idempotent", "--output", $sqlPath)
    if ($generated.ExitCode -ne 0 -or -not (Test-Path $sqlPath)) {
        $generated.Output | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
        Stop-WithError "Migration SQL'i üretilemedi — yukarıya bakın."
    }
    $digest = Get-MigrationDigest $sqlPath
    # What is applied is not shown or flagged; what is pending but not in the script was not reviewed, and is not applied.
    $notInScript = @($pending | Where-Object { -not $digest.Migrations.Contains($_.Name) })
    if ($notInScript.Count -gt 0) {
        Stop-WithError (@("Şu migration'lar üretilen SQL'de yok, gözden geçirilemedi; uygulanmadı:") + ($notInScript | ForEach-Object { "  • $($_.Name)" }))
    }
    $flagged = @($digest.Flagged | Where-Object { $_.Migration -in $pending.Name })

    Write-Host ""
    Write-BoxTop "PROD'a uygulanacak migration: $($pending.Count)" -Color Yellow
    Write-BoxRow -Border Yellow
    foreach ($migration in $pending) {
        $kinds = $digest.Migrations[$migration.Name]
        $items = if ($kinds -and $kinds.Count) { @($kinds.Keys | ForEach-Object { "$($kinds[$_]) $_" }) } else { @("veritabanında değişiklik yok") }
        Write-BoxRow -Border Yellow -Parts "• ", "Yellow", $migration.Name, "White"
        # As many as fit the box on a line, the rest on the next one.
        $line = ""
        foreach ($item in $items) {
            if ($line -and ("$line, $item,").Length -gt $boxWidth - 6) { Write-BoxRow -Border Yellow -Parts "  ", "Gray", "$line,", "Gray"; $line = "" }
            $line = if ($line) { "$line, $item" } else { $item }
        }
        Write-BoxRow -Border Yellow -Parts "  ", "Gray", $line, "Gray"
    }
    Write-BoxRow -Border Yellow
    if ($flagged.Count -eq 0) {
        Write-BoxRow -Border Yellow -Parts "✓ ", "Green", "Veri silebilecek adım yok.", "Green"
    }
    else {
        Write-BoxRow -Border Yellow -Parts "⚠ ", "Red", "Veri silebilecek adımlar — bunlara bakın:", "Red"
        foreach ($group in $flagged | Group-Object Migration, What) {
            $first = $group.Group[0]
            Write-BoxRow -Border Yellow -Parts "  ", "Gray", "$($first.Migration): $($group.Count) $($first.What)", "Red"
        }
    }
    Write-BoxRow -Border Yellow
    Write-BoxBottom -Color Yellow
    foreach ($danger in $flagged) { Write-Host "    $($danger.Sql)" -ForegroundColor DarkRed }
    Write-Step "SQL'in tamamı: $sqlPath"
    Write-Host ""
    Write-Host "  Yeni sürümle birlikte uygulanacaksa sıra:" -ForegroundColor White
    Write-Host "    1. app_offline.htm'yi siteye koy" -ForegroundColor Gray
    Write-Host "    2. Migration'ları uygula" -ForegroundColor Gray
    Write-Host "    3. Yeni dosyaları yükle" -ForegroundColor Gray
    Write-Host "    4. app_offline.htm'yi siteden sil" -ForegroundColor Gray
    [pscustomobject]@{ Pending = $pending; Flagged = $flagged }
}

# Applies what Show-ProdMigrationPlan showed: asks for "PROD", has the RFID app back PROD up, and runs the migrations
# only once that backup says it succeeded.
function Invoke-ProdMigrationApply {
    param([pscustomobject]$Plan)
    $pending = $Plan.Pending
    $points = @("Önce yedek alınır; alınamazsa hiçbir şey uygulanmaz",
        "Sitede app_offline.htm olmalı: eski kod çalışmasın",
        "PROD veritabanının yapısı değişecek", "Yukarıdaki migration'lar sırayla uygulanır")
    if ($Plan.Flagged.Count -gt 0) { $points += "İşaretli adımlar veri silebilir: geri dönüş yedekten olur" }
    Confirm-Prod "DİKKAT: PROD MIGRATION" $points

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
    if ($left.Count -gt 0) { Stop-WithError (@("Uygulandı denildi ama hâlâ eksik görünenler var:") + ($left | ForEach-Object { "  • $($_.Name)" })) }
    Write-Host ""
    Write-Parts "✓ ", "Green", "PROD veritabanı güncel", "Green", ": ", "White", "$($pending.Count)", "Cyan", " migration uygulandı.", "White"
}

# 4 — what is missing, then the question.
function Invoke-ProdMigration {
    # The build writes into the backend's bin, which a running backend holds.
    Assert-PortsFree @($apiPort)
    $plan = Show-ProdMigrationPlan
    if ($plan) { Invoke-ProdMigrationApply $plan }
    Exit-Script 0
}

# ─── 5 / 6 · Publish package ──────────────────────────────────────────────────

# The steps Publish.ps1 reports in its status file (its Set-Status calls: angular, dotnet|<folder>, extras, then done|… or
# failed|…), as each reads while it runs and once it is done.
$publishSteps = [ordered]@{
    angular = @{ Doing = "Angular derleniyor"; Done = "Angular derlendi" }
    dotnet  = @{ Doing = ".NET yayınlanıyor"; Done = ".NET yayınlandı" }
    extras  = @{ Doing = ".env ve app_offline.htm yazılıyor"; Done = ".env ve app_offline.htm hazır" }
}

# Publish.ps1 holds this named lock while it runs, wherever it was started from (the name is the same there). It would
# refuse a second run itself, in its tab; asking first says so here, before a tab is opened.
function Test-PublishRunning {
    $lock = $null
    if ([System.Threading.Mutex]::TryOpenExisting("Global\KuyumSmart.Publish", [ref]$lock)) { $lock.Dispose(); return $true }
    $false
}

function Format-Took { param([TimeSpan]$Span) "{0}:{1:00}" -f [int][Math]::Floor($Span.TotalMinutes), $Span.Seconds }

# One line of live progress, from text/colour pairs. Without -Final it stays open, and the next call rewrites it in place;
# Clear-LiveLine wipes it. Used by the publish steps and by the wait for a launch.
$liveWidth = 80

function Write-LiveLine {
    param([string[]]$Parts, [switch]$Final)
    Write-Host "`r  " -NoNewline
    $length = Write-Segments $Parts
    Write-Host (" " * [Math]::Max(0, $liveWidth - $length)) -NoNewline:(-not $Final)
}

function Clear-LiveLine { Write-Host ("`r" + (" " * $liveWidth) + "`r") -NoNewline }

# True once Esc is pressed. Nothing to read when the input is redirected (a test, a pipe).
function Test-CancelKey {
    if (-not $script:canCancel) { return $false }
    while ([Console]::KeyAvailable) {
        if ([Console]::ReadKey($true).Key -eq [ConsoleKey]::Escape) { return $true }
    }
    $false
}

# One second of waiting that answers Esc within a tenth of it. True when Esc was pressed.
function Wait-Tick {
    for ($tenth = 0; $tenth -lt 10; $tenth++) {
        Start-Sleep -Milliseconds 100
        if (Test-CancelKey) { return $true }
    }
    $false
}

# Ends a publish that is still running — its tab's whole process tree, npm, node and dotnet included — and removes the
# package folder it left half made. Only a folder Publish.ps1 marked unfinished (its .publish-incomplete marker, the same
# name there) is touched. Returns "none" (nothing to remove), "removed" or "stuck" (something still holds the folder).
function Stop-PublishRun {
    param([string]$PackageFolder, [string[]]$Tabs)
    # Only the publish tab: tabs of a dev server started earlier from this window are not this run's to close. It may have
    # been opened a moment ago, so its shell is waited for.
    [void](Stop-Tabs $Tabs -Await)
    if (-not $PackageFolder -or -not (Test-Path (Join-Path $PackageFolder ".publish-incomplete"))) { return "none" }
    # The killed tree lets go of its files a moment later. A half package is of no use, so the folder goes too — an empty
    # folder left on the Desktop would only look like a package.
    $removed = Wait-Until {
        try { Remove-Item $PackageFolder -Recurse -Force -ErrorAction Stop; $true } catch { -not (Test-Path $PackageFolder) }
    } -Seconds 3
    if ($removed) { "removed" } else { "stuck" }
}

# The lines Publish.ps1 has written to its status file so far.
function Read-PublishStatus {
    param([string]$StatusFile)
    @(try { Get-Content $StatusFile -ErrorAction Stop } catch { })
}

# The package folder Publish.ps1 named when its .NET step began, or nothing if it had not got that far.
function Get-PublishFolder {
    param([string]$StatusFile)
    $line = Read-PublishStatus $StatusFile | Where-Object { $_ -like 'dotnet|*' } | Select-Object -Last 1
    if ($line) { $line.Substring('dotnet|'.Length) }
}

# Follows Publish.ps1 through its status file until it says done or failed — or until it has to be given up on: Esc, its tab
# gone, 30 minutes. It only watches; ending a build that may still be going is the caller's (Stop-PublishRun). The build's
# own output stays in its tab. Returns Ok and Took, Folder and Offline when done, Message when not, and Stopped (Cancelled)
# when the build may still be going.
function Wait-Publish {
    param([string]$StatusFile, [string[]]$Tabs)
    $started = Get-Date
    $stepStarted = $started
    $current = $null
    $seen = 0
    $tick = 0
    $shell = $null   # the publish tab's shell, once found: it is what tells that the tab is still there
    $hint = if ($script:canCancel) { @("   ", "Gray", " Esc ", $keyColor, " iptal", "DarkGray") } else { @() }
    $end = $null
    while (-not $end) {
        $lines = @(Read-PublishStatus $StatusFile)   # @(): a single line would come back as a string, not an array
        while ($seen -lt $lines.Count -and -not $end) {
            $kind, $detail = $lines[$seen] -split '\|', 2
            $seen++
            switch ($kind) {
                { $publishSteps.Contains($_) } {
                    if ($current) { Write-LiveLine "✓ ", "Green", $publishSteps[$current].Done, "White", "  $(Format-Took ((Get-Date) - $stepStarted))", "Cyan" -Final }
                    $current = $kind
                    $stepStarted = Get-Date
                }
                "done" { $paths = $detail -split '\|', 2; $end = @{ Ok = $true; Folder = $paths[0]; Offline = $paths[1] } }
                "failed" { $end = @{ Ok = $false; Message = $detail } }
            }
        }
        if ($end) { break }
        if ($current) {
            Write-LiveLine (@("› ", "Yellow", "$($publishSteps[$current].Doing)…", "Yellow", "  $(Format-Took ((Get-Date) - $stepStarted))", "DarkGray") + $hint)
        }

        # The tab stays open when the build is over, so a tab that is gone without a word was closed or crashed. Its shell is
        # looked for, every third second (the lookup is a WMI query), until it shows; one that never shows in 20 seconds
        # counts as gone.
        $tick++
        $elapsed = (Get-Date) - $started
        if (-not $shell -and $tick % 3 -eq 1) { $shell = Find-TabShells $Tabs | Select-Object -First 1 }
        $gone = if ($shell) { -not (Get-Process -Id $shell.ProcessId -ErrorAction SilentlyContinue) } else { $elapsed.TotalSeconds -gt 20 }
        if ($gone) { $end = @{ Ok = $false; Stopped = $true; Message = "Sekme kapandı, yayın paketi tamamlanmadı." } }
        elseif ($elapsed.TotalMinutes -gt 30) { $end = @{ Ok = $false; Stopped = $true; Message = "30 dakikada bitmedi." } }
        elseif (Wait-Tick) { $end = @{ Ok = $false; Stopped = $true; Cancelled = $true; Message = "İptal edildi." } }
    }

    # The step that was open when it ended is closed here, so no line is left open.
    if ($current) {
        $span = Format-Took ((Get-Date) - $stepStarted)
        if ($end.Ok) { Write-LiveLine "✓ ", "Green", $publishSteps[$current].Done, "White", "  $span", "Cyan" -Final }
        else { Write-LiveLine "✗ ", "Red", $publishSteps[$current].Doing, "Red", "  $span", "DarkGray" -Final }
    }
    $end.Took = Format-Took ((Get-Date) - $started)
    [pscustomobject]$end
}

# After a PROD package: look at what PROD lacks and offer to apply it here — what 4 does, without leaving this window.
function Invoke-PostPublishMigrations {
    param([string]$OfflineFile)
    Write-Host ""
    Write-Parts "› ", "DarkGray", "PROD", "Red", " veritabanında eksik migration var mı bakılıyor…", "White"
    # The look builds the backend into its bin, which a running backend holds (as in 4).
    if (-not (Request-FreePorts @($apiPort) -For "PROD migration'larına bakmak" -No "Hayır, bakmadan geç (sonra menüden 4)")) {
        Write-Step "Migration'lara BAKILMADI. Gerekirse menüden 4." -Mark "✗" -Color Yellow
        return
    }
    $plan = Show-ProdMigrationPlan
    if (-not $plan) { return }
    Write-Host ""
    Write-LabeledPath "app_offline  " $OfflineFile "Yellow"
    $answer = Read-Choice "Migration'lar şimdi PROD'a uygulansın mı?" @(
        @("E", "Evet, uygula (app_offline.htm sitede olmalı)"),
        @("Enter", "Hayır, şimdi değil (sonra menüden 4)"))
    if ($answer -eq "E") { Invoke-ProdMigrationApply $plan }
    else { Write-Step "Uygulanmadı. Hazır olunca menüden 4." }
}

# A package for PROD is built from this working tree as it stands, so whatever is uncommitted goes into it — other
# sessions' half-done work too, since they all share this tree. Asked, not refused: the owner may mean it.
function Confirm-CleanTree {
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) { return }
    $changes = @(git -C $PSScriptRoot status --porcelain 2>$null)
    if ($LASTEXITCODE -ne 0 -or $changes.Count -eq 0) { return }
    Write-Host ""
    Write-Parts "! ", "Yellow", "Commit edilmemiş $($changes.Count) dosya var. PROD paketine bunlar da girer:", "White"
    $changes | Select-Object -First 6 | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
    if ($changes.Count -gt 6) { Write-Host "    … ve $($changes.Count - 6) dosya daha" -ForegroundColor DarkGray }
    $answer = Read-Choice "PROD paketi yine de hazırlansın mı?" @(
        @("E", "Evet, hazırla"),
        @("Enter", "Hayır, vazgeç"))
    if ($answer -ne "E") {
        Write-Step "Vazgeçildi. Önce commit edin ya da yarım işlerin bitmesini bekleyin."
        Exit-Script 1
    }
}

# Publish.ps1 does the work in a tab of its own; the choice only picks its -Environment. The tab stays open when it is
# over, so a failure can be read there.
function Invoke-Publish {
    param([string]$Environment)
    if (Test-PublishRunning) {
        Stop-WithError "Başka bir yayın paketi hazırlanıyor — ikisi aynı klasörlere derler. Biri bitince tekrar deneyin."
    }
    if ($Environment -eq "Production") { Confirm-CleanTree }
    # Publish.ps1 creates the file with its first status line.
    $statusFile = Join-Path (Get-WorkFolder) "publish-status-$(Get-Date -Format 'yyyyMMdd-HHmmss').txt"
    $tab = "Yayın paketi"
    $publishScript = Join-Path $PSScriptRoot "Publish.ps1"
    # Both paths go inside single quotes in the tab's command: a quote in one (a profile named O'Brien) is doubled.
    $quotedScript = $publishScript.Replace("'", "''")
    $quotedStatus = $statusFile.Replace("'", "''")

    Write-Host ""
    Write-Step "Derleme '$tab' sekmesinde; ayrıntısı orada, burada adımlar:"
    Write-Host ""
    $tabs = @()
    $result = $null
    try {
        $tabs += Start-Tab $tab $PSScriptRoot "& '$quotedScript' -Environment $Environment -StatusFile '$quotedStatus'" $tabColors.Publish
        $result = Wait-Publish $statusFile $tabs
    }
    finally {
        # Whatever ends the wait short of Publish.ps1's own word — Esc, the tab gone, the clock, Ctrl+C — takes the build with
        # it: a tab left building unseen would hold the publish lock and the folders.
        $package = Get-PublishFolder $statusFile
        if (-not $result -or $result.Stopped) { $cleanup = Stop-PublishRun $package $tabs }
        Remove-Item $statusFile -ErrorAction SilentlyContinue
    }

    Write-Host ""
    if (-not $result.Ok) {
        if ($result.Cancelled) { Write-Parts "! ", "Yellow", "Yayın paketi iptal edildi", "Yellow" }
        else { Write-Step "Yayın paketi hazırlanamadı: $($result.Message)" -Mark "✗" -Color Red }
        switch ($cleanup) {
            "removed" { Write-Step "Yarım kalan paket klasörü silindi: $package" }
            "stuck" { Write-Step "Yarım kalan paket klasörü silinemedi, bir şey tutuyor: $package — kullanmayın, elle silin." -Mark "!" -Color Yellow }
        }
        if (@(Find-TabShells $tabs).Count -gt 0) { Write-Step "Çıktının tamamı '$tab' sekmesinde." }
        Exit-Script 1
    }
    Write-Parts "✓ ", "Green", "Yayın paketi hazır", "Green", "  $($result.Took)", "Cyan"
    Write-LabeledPath "Paket        " $result.Folder "Cyan"
    Write-LabeledPath "app_offline  " $result.Offline "Yellow"
    Write-Parts "                 siteye ilk bu konur, en son silinir; paketin içinde değil.", "DarkYellow"

    if ($Environment -eq "Production") { Invoke-PostPublishMigrations $result.Offline }
    else { Write-Step "Migration: test sitesi (Development) ilk açılışta kendisi uygular." }
    Exit-Script 0
}

# ─── Run ──────────────────────────────────────────────────────────────────────

# 1–3: the backend and the frontend (and the tunnel) in tabs of their own; this window stays as the control window.
function Invoke-Launch {
    param([string]$Mode)
    $m = $modes[$Mode]
    $prod = $Mode -eq "Prod"
    Assert-PortsFree @($apiPort, $webPort)
    if ($prod) {
        Confirm-Prod "DİKKAT: PROD" @(
            "PROD veritabanı: gerçek müşterilerin verisi",
            "'Gerçek fatura' açık: buradan kesilen fatura gerçektir",
            "Arka plan işleri prod sunucusunda kalır, burada çalışmaz"
        )
        Write-Host ""
        $pending = @(Get-ProdMigrations | Where-Object Pending)
        if ($pending.Count -gt 0) {
            Stop-WithError (@("PROD veritabanında eksik migration var; Production açılışta uygulamaz:") +
                ($pending | ForEach-Object { "  • $($_.Name)" }) + @("Önce menüden 4 ile uyhandeın, sonra tekrar açın."))
        }
        Write-Step "PROD veritabanında eksik migration yok." -Mark "✓" -Color Green
    }

    if (-not (Test-Path (Join-Path $angularPath "node_modules"))) {
        Write-Step "node_modules yok, npm install çalışıyor…"
        Push-Location $angularPath
        try {
            npm install
            if ($LASTEXITCODE -ne 0) { Stop-WithError "npm install bitmedi (çıkış kodu $LASTEXITCODE) — yukarıya bakın; sunucular açılmadı." }
        }
        finally { Pop-Location }
    }

    $backendSetup = @()
    if ($WithObservability) {
        Write-Step "Aspire Dashboard açılıyor (http://localhost:18888)…"
        docker compose -f (Join-Path $PSScriptRoot "docker-compose.observability.yml") up -d | Out-Null
        $backendSetup += "`$env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://localhost:4318'"
    }

    $apiTab = if ($prod) { "WebApi (PROD)" } else { "WebApi" }
    $apiRun = if ($prod) { "dotnet run --no-build --no-launch-profile" } else { "dotnet watch" }
    if ($prod) {
        $backendSetup += $prodEnvironment.Keys | ForEach-Object { "`$env:$_ = '$($prodEnvironment[$_])'" }
        $backendSetup += "Write-Host 'PROD — aşağıda Hosting environment: Production yazmalı' -ForegroundColor Red"
    }
    $parts = @(
        [pscustomobject]@{ Name = "Backend"; Where = "http://localhost:$apiPort"; Tab = $apiTab; Ready = { Test-Port $apiPort } },
        [pscustomobject]@{ Name = "Frontend"; Where = "http://localhost:$webPort"; Tab = "Angular"; Ready = { Test-Port $webPort } }
    )
    if ($Mode -eq "Phone") {
        $parts += [pscustomobject]@{ Name = "Tünel"; Where = "https://frontend.kuyumsmart.com"; Tab = "Cloudflare Tunnel"; Ready = { Test-Tunnel } }
    }

    $environmentLine = if ($prod) { "Production, PROD veritabanı" } else { "Development, test veritabanı" }

    # Esc ends the wait and closes what this run opened — only that, not tabs of an earlier run. Ctrl+C does the same, from
    # the first tab on: a tab left starting unseen would hold ports 5122/4201. $cancelled stays $null when the wait is
    # interrupted.
    $tabs = @()
    $cancelled = $null
    try {
        $tabs += Start-Tab $apiTab $apiPath (($backendSetup + $apiRun) -join "`n") $(if ($prod) { $tabColors.Prod } else { $tabColors.Backend })
        Start-Sleep -Milliseconds 500
        $tabs += Start-Tab "Angular" $angularPath $(if ($Mode -eq "Phone") { "npm run start:tunnel" } else { "npm start" }) $tabColors.Frontend
        if ($Mode -eq "Phone") {
            Start-Sleep -Milliseconds 500
            $tabs += Start-Tab "Cloudflare Tunnel" $PSScriptRoot "cloudflared tunnel run kuyumsmart" $tabColors.Tunnel
        }

        Write-Host ""
        Write-BoxTop "KuyumSmart — $(Get-FullTitle $Mode)" -Color $m.Color
        Write-BoxRow -Border $m.Color
        Write-BoxRow -Border $m.Color -Parts "Ortam     ", "Gray", $environmentLine, $(if ($prod) { "Red" } else { "Cyan" })
        Write-BoxRow -Border $m.Color -Parts "Frontend  ", "Gray", "http://localhost:$webPort", "White"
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

        $cancelled = Wait-Ready $parts $Mode
    }
    finally {
        if ($cancelled -ne $false) { $closed = Stop-Tabs $tabs -Await }
    }
    if ($cancelled) {
        Write-Parts "! ", "Yellow", "Açılış iptal edildi", "Yellow", "; $closed sekme kapatıldı.", "White"
        Write-Host ""
        return
    }

    # Started from the menu, this window goes straight back to it — the next choice is one number away; S shows the status
    # again and K closes what was opened (Read-Mode offers both while there is something to show or close). With -Mode there
    # is no menu, so this window stays as the control window until K.
    Write-Host ""
    if ($script:menuLoop) {
        $script:launchParts = $parts
        return
    }
    while ($true) {
        Write-Question "Ne yapılsın?" @(@("Enter", "Açılanlar çalışıyor mu, bak"), @("K", "Açılan sekmeleri kapat"), @("C", "Ekranı temizle"))
        $answer = Read-Answer
        if ($null -eq $answer) { return }
        if ($answer -in "k", "kapat") { Close-Started; return }
        if ($answer -ieq "c" -or $answer -in $clearWords) { Clear-Screen }
        Show-Status $parts
    }
}

# A menu this script shows is asked again after each action, so the next choice is one number away; with -Mode the one
# run is all there is.
$script:menuLoop = -not $Mode
$again = $false
do {
    $script:built = $false
    $script:lastExit = 0
    if ($script:menuLoop) {
        $Host.UI.RawUI.WindowTitle = "KuyumSmart"
        $choice = Read-Mode -Again:$again
        if (-not $choice) { break }
        $again = $true
        $Mode = $choice
    }
    $m = $modes[$Mode]
    $Host.UI.RawUI.WindowTitle = "KuyumSmart — $(Get-FullTitle $Mode)"
    try {
        if ($Mode -eq "Migrate") { Invoke-ProdMigration }
        elseif ($Mode -eq "Cleanup") { Invoke-Cleanup }
        elseif ($m.Publish) { Invoke-Publish $m.Publish }
        else { Invoke-Launch $Mode }
    }
    catch [MenuAbort] { }
    catch {
        # Anything else that goes wrong in an action is said, and the menu is asked again: ending here would leave the
        # tabs this window opened with no way to close them. With -Mode there is no menu to go back to.
        if (-not $script:menuLoop) { throw }
        Write-Host ""
        Write-Host "  ✗ Beklenmeyen hata: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host ""
        $script:lastExit = 1
    }
} while ($script:menuLoop)
exit $script:lastExit