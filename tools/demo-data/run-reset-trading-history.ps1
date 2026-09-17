<#
.SYNOPSIS
    Test DB'de bir tenant'in alim-satim gecmisini siler.

.DESCRIPTION
    Fisler ve karlari, kasa islemleri, hareketleri ve bakiyeleri, kasa transfer
    ve sayimlari, cari hesaplar ve hareketleri, bildirimler. Satilmis urunler
    rafa doner. Tenant hic islem yapmamis gibi kalir.

    DOKUNULMAZ: urunler ve gorselleri, musteriler, AI Studio, magazalar, kasalar,
    kasa yetkileri, hurda milyemi ve sarrafiye carpanlari, banka hesaplari, kart
    komisyonlari, abonelik, kullanicilar, kategoriler, envanter sayimlari,
    transfer talepleri.

    GERI ALINAMAZ. Yedek almadan calistirma.

    Baglantiyi src/backend/Api/.env icindeki ConnectionStrings__TestConnection'dan
    okur. Hedefin KuyumSmartTest oldugunu hem burada hem SQL icinde dogrular; SQL
    ayrica tenant adini da dogrular.

    ONBELLEK. HybridCache bellekte tutuluyor (L2 Redis yok), yani dogrudan SQL ile
    silmek onbellegi dusurmez: gun sonu eski rakamlari gostermeye devam eder.
    Silme bittikten sonra API'yi yeniden baslat.

.PARAMETER TenantId
    Temizlenecek tenant. Varsayilan 1 (Goldman).

.PARAMETER Force
    Onay sorusunu atlar.

.PARAMETER WhatIfOnly
    Hicbir sey yazmaz; yalnizca hedefi ve mevcut satir sayilarini raporlar.

.EXAMPLE
    .\tools\demo-data\run-reset-trading-history.ps1 -WhatIfOnly

.EXAMPLE
    .\tools\demo-data\run-reset-trading-history.ps1
#>
[CmdletBinding()]
param(
    [int]    $TenantId = 1,
    [switch] $Force,
    [switch] $WhatIfOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$scriptDir = Split-Path -Parent $PSCommandPath
$repoRoot = Split-Path -Parent (Split-Path -Parent $scriptDir)
$envFile = Join-Path $repoRoot 'src/backend/Api/.env'
$sqlFile = Join-Path $scriptDir '06-reset-trading-history.sql'

. (Join-Path (Split-Path -Parent $scriptDir) '_common.ps1')

$expectedDb = 'KuyumSmartTest'

foreach ($f in @($envFile, $sqlFile)) {
    if (-not (Test-Path $f)) { throw "Bulunamadi: $f" }
}

$sqlcmd = Resolve-ToolSqlcmd
$conn = Resolve-ToolConnection -EnvFile $envFile -EnvKeyName 'ConnectionStrings__TestConnection' -ExpectedDb $expectedDb
$auth = if ($conn.User) { @('-U', $conn.User, '-P', $conn.Password) } else { @('-E') }
$common = @('-S', $conn.Server, '-d', $conn.Database) + $auth + @('-C', '-I', '-b', '-l', '60', '-t', '300')

Write-Host ''
Write-Host "  Sunucu       : $($conn.Server)" -ForegroundColor DarkGray
Write-Host "  Veritabani   : $($conn.Database) (TEST)" -ForegroundColor Cyan
Write-Host "  Tenant       : $TenantId" -ForegroundColor Cyan
Write-Host ''

# --- Mevcut durum ------------------------------------------------------------
$probe = @"
SET NOCOUNT ON;
DECLARE @T int = $TenantId;
SELECT 'Tenant                 : ' + ISNULL((SELECT Name FROM Tenants WHERE Id = @T), '(YOK)');
SELECT 'Fisler                 : ' + CAST(COUNT(*) AS varchar(10)) FROM SaleDocuments WHERE TenantId = @T;
SELECT 'Kasa islemleri         : ' + CAST(COUNT(*) AS varchar(10)) FROM VaultTransactions WHERE TenantId = @T;
SELECT 'Kasa hareketleri       : ' + CAST(COUNT(*) AS varchar(10)) FROM VaultMovements WHERE TenantId = @T;
SELECT 'Kasa bakiyeleri        : ' + CAST(COUNT(*) AS varchar(10)) FROM VaultBalances WHERE TenantId = @T;
SELECT 'Cari hesaplar          : ' + CAST(COUNT(*) AS varchar(10)) FROM CurrentAccounts WHERE TenantId = @T;
SELECT 'Cari hareketler        : ' + CAST(COUNT(*) AS varchar(10)) FROM CurrentAccountEntries WHERE TenantId = @T;
SELECT 'Bildirimler            : ' + CAST(COUNT(*) AS varchar(10)) FROM Notifications WHERE TenantId = @T;
SELECT 'Satilmis urun          : ' + CAST(COUNT(*) AS varchar(10)) + ' (rafa donecek)' FROM Products WHERE TenantId = @T AND SoldAt IS NOT NULL;
SELECT 'Urun (dokunulmaz)      : ' + CAST(COUNT(*) AS varchar(10)) FROM Products WHERE TenantId = @T;
SELECT 'Musteri (dokunulmaz)   : ' + CAST(COUNT(*) AS varchar(10)) FROM Customers WHERE TenantId = @T;
SELECT 'AI Studio (dokunulmaz) : ' + CAST(COUNT(*) AS varchar(10)) FROM AiStudioAssets WHERE TenantId = @T;
"@

Write-Host 'Mevcut durum:' -ForegroundColor Yellow
& $sqlcmd @($common + @('-h', '-1', '-W', '-Q', $probe))
if ($LASTEXITCODE -ne 0) { throw "Baglanti kontrolu basarisiz (cikis $LASTEXITCODE)." }
Write-Host ''

if ($WhatIfOnly) {
    Write-Host 'WhatIfOnly — hicbir sey silinmedi.' -ForegroundColor Yellow
    return
}

# --- Onay --------------------------------------------------------------------
if (-not $Force) {
    Write-Host "TEST veritabaninda ('$($conn.Database)') $TenantId numarali tenant'in" -ForegroundColor Red
    Write-Host 'ALIM-SATIM GECMISI TAMAMEN SILINECEK. Geri alinamaz.'                  -ForegroundColor Red
    $answer = Read-Host 'Devam edilsin mi? (evet/hayir)'
    if ($answer -notin @('evet', 'e', 'yes', 'y')) {
        Write-Host 'Iptal edildi.' -ForegroundColor Yellow
        return
    }
    Write-Host ''
}

# --- Calistir ----------------------------------------------------------------
$isGoSqlcmd = Test-ToolGoSqlcmd $sqlcmd
$codepage = if ($isGoSqlcmd) { @() } else { @('-f', '65001') }
& $sqlcmd @($common + $codepage + @('-h', '-1', '-W', '-i', $sqlFile))
$code = $LASTEXITCODE

Write-Host ''
if ($code -ne 0) {
    Write-Host "BASARISIZ (cikis $code). Script tek transaction icinde calisir —" -ForegroundColor Red
    Write-Host 'hicbir sey silinmedi.'                                            -ForegroundColor Red
    exit $code
}

Write-Host 'TAMAM.' -ForegroundColor Green
Write-Host ''
Write-Host 'SIMDI API''YI YENIDEN BASLAT.' -ForegroundColor Yellow
Write-Host 'Onbellek bellekte; yeniden baslatilmazsa Gun Sonu silinmis rakamlari'
Write-Host 'gostermeye devam eder.'
