<#
.SYNOPSIS
    ExchangeRates'ten artik okunmayan sarrafiye kotasyonlarini parti parti siler.

.DESCRIPTION
    purge-retired-rate-codes.sql'i calistirir. Ne sildigi, neden migration'da
    olmadigi ve parti boyu o dosyanin basinda.

    HEDEF. Varsayilan TEST: .env'deki ConnectionStrings__TestConnection ve
    KuyumSmartTest. -Target Prod ile ConnectionStrings__ProdConnection ve
    KuyumSmart. Veritabani adi hem burada (baglanti dizesinde) hem SQL'de
    (DB_NAME()) dogrulanir; ikisi birden degismedikce yanlis hedefe gidilmez.
    Prod'da onay icin veritabani adinin kendisi yazilir.

    NE ZAMAN. Deploy'dan SONRA (yeni kod bu satirlari zaten okumuyor), tezgahin
    sakin oldugu bir saatte. Durdurulabilir ve tekrar calistirilabilir.

.PARAMETER Target
    Test (varsayilan) ya da Prod.

.PARAMETER BatchSize
    Parti basina en fazla satir. Varsayilan 4000 - 5000 kilitlik tablo kilidi
    esiginin altinda. 1-4999.

.PARAMETER PauseMs
    Partiler arasi bekleme. Varsayilan 200 ms. 0-60000.

.PARAMETER EnvFile
    Baglanti dizesinin okunacagi .env. Varsayilan src/backend/Api/.env. Baska
    bir dosya verilse de veritabani adi dogrulamasi aynen gecerli.

.PARAMETER Force
    Onay sorusunu atlar.

.PARAMETER WhatIfOnly
    Hicbir sey silmez; hedefi ve silinecek satir sayisini raporlar.

.EXAMPLE
    .\tools\maintenance\run-purge-retired-rate-codes.ps1 -WhatIfOnly

.EXAMPLE
    .\tools\maintenance\run-purge-retired-rate-codes.ps1 -Target Prod
#>
[CmdletBinding()]
param(
    [ValidateSet('Test', 'Prod')]
    [string] $Target = 'Test',

    [ValidateRange(1, 4999)]
    [int] $BatchSize = 4000,

    [ValidateRange(0, 60000)]
    [int] $PauseMs = 200,

    [string] $EnvFile,

    [switch] $Force,
    [switch] $WhatIfOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Bu dosya tools/maintenance/ icinde; repo koku iki ust klasor.
$scriptDir = Split-Path -Parent $PSCommandPath
$toolsDir  = Split-Path -Parent $scriptDir
$repoRoot  = Split-Path -Parent $toolsDir
$sqlFile   = Join-Path $scriptDir 'purge-retired-rate-codes.sql'
if (-not $EnvFile) { $EnvFile = Join-Path $repoRoot 'src/backend/Api/.env' }

. (Join-Path $toolsDir '_common.ps1')

# Yazmayi bekledigimiz veritabani. SQL'e de verilir ve orada DB_NAME() ile
# karsilastirilir.
$targets = @{
    Test = @{ EnvKey = 'ConnectionStrings__TestConnection'; Database = 'KuyumSmartTest' }
    Prod = @{ EnvKey = 'ConnectionStrings__ProdConnection'; Database = 'KuyumSmart' }
}
$expectedDb = $targets[$Target].Database

foreach ($f in @($EnvFile, $sqlFile)) {
    if (-not (Test-Path $f)) { throw "Bulunamadi: $f" }
}

$sqlcmd = Resolve-ToolSqlcmd
$conn   = Resolve-ToolConnection -EnvFile $EnvFile -EnvKeyName $targets[$Target].EnvKey -ExpectedDb $expectedDb

$auth = if ($conn.User) { @('-U', $conn.User, '-P', $conn.Password) } else { @('-E') }

# -I  QUOTED_IDENTIFIER ON — demo betikleriyle ayni kural.
# -b  hata olursa sifirdan farkli don.
# -t 0  sorgu zaman asimi yok: dongu tek batch ve buyuk tabloda dakikalar surebilir;
#       her DELETE yine de kendi kisa transaction'i.
$common = @('-S', $conn.Server, '-d', $conn.Database) + $auth + @('-C', '-I', '-b', '-l', '60', '-t', '0')

$isGoSqlcmd = Test-ToolGoSqlcmd $sqlcmd
$codepage = if ($isGoSqlcmd) { @() } else { @('-f', '65001') }

function Invoke-Purge([int] $CountOnly) {
    $vars = @(
        '-v', "ExpectedDb=$expectedDb",
        '-v', "BatchSize=$BatchSize",
        '-v', "PauseMs=$PauseMs",
        '-v', "CountOnly=$CountOnly"
    )
    $runArgs = $common + $codepage + $vars + @('-h', '-1', '-W', '-i', $sqlFile)
    # Out-Host: fonksiyon yalnizca cikis kodunu dondurur, sqlcmd satirlarini degil.
    & $sqlcmd @runArgs | Out-Host
    return $LASTEXITCODE
}

$label = if ($Target -eq 'Prod') { 'PROD' } else { 'TEST' }
$color = if ($Target -eq 'Prod') { 'Red' } else { 'Cyan' }

Write-Host ''
Write-Host "  Sunucu       : $($conn.Server)"            -ForegroundColor DarkGray
Write-Host "  Veritabani   : $($conn.Database) ($label)" -ForegroundColor $color
Write-Host "  Parti        : $BatchSize satir, $PauseMs ms ara" -ForegroundColor DarkGray
Write-Host ''

# --- Mevcut durum ------------------------------------------------------------
Write-Host 'Mevcut durum:' -ForegroundColor Yellow
$code = Invoke-Purge -CountOnly 1
if ($code -ne 0) { throw "Sayim basarisiz (cikis $code)." }
Write-Host ''

if ($WhatIfOnly) {
    Write-Host 'WhatIfOnly - hicbir sey silinmedi.' -ForegroundColor Yellow
    return
}

# --- Onay --------------------------------------------------------------------
if (-not $Force) {
    Write-Host "$label veritabaninda ('$($conn.Database)') sarrafiye kur satirlari SILINECEK." -ForegroundColor $color
    Write-Host 'Parti parti, her parti kendi transaction''inda; durdurulabilir.'              -ForegroundColor $color
    $expectedAnswer = if ($Target -eq 'Prod') { $conn.Database } else { 'evet' }
    $answer = Read-Host "Devam etmek icin '$expectedAnswer' yaz"
    if ($answer -cne $expectedAnswer) {
        Write-Host 'Iptal edildi.' -ForegroundColor Yellow
        return
    }
    Write-Host ''
}

# --- Calistir ----------------------------------------------------------------
$code = Invoke-Purge -CountOnly 0

Write-Host ''
if ($code -ne 0) {
    Write-Host "BASARISIZ (cikis $code). Biten partiler silindi; yarim kalan parti geri alindi." -ForegroundColor Red
    Write-Host 'Tekrar calistirmak guvenli.'                                                     -ForegroundColor Red
    exit $code
}

Write-Host 'TAMAM.' -ForegroundColor Green
