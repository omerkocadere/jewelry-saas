<#
.SYNOPSIS
    Test DB'de tenant 1'in (Goldman) alim-satim gecmisini siler.

.DESCRIPTION
    Fisler, karlari ve faturalari, mal alislari, kasa islemleri, hareketleri ve bakiyeleri, kasa transfer
    ve sayimlari, cari hareketler ve bakiyeler, bildirimler. Fisle satilmis
    urunler rafa doner; fissiz satilanlar (her satisin fisi olmadan once
    satilmis isaretlenenler) satilmis kalir. Tenant hic islem yapmamis gibi kalir.

    DOKUNULMAZ: urunler ve gorselleri, musteriler ve cari hesaplari, AI Studio, magazalar, kasalar,
    kasa yetkileri, hasa donusum carpanlari ve gunun has fiyati, banka hesaplari,
    kart komisyonlari, abonelik, kullanicilar, kategoriler, envanter sayimlari,
    transfer talepleri.

    GERI ALINAMAZ. Yedek almadan calistirma.

    Baglantiyi src/backend/Api/.env icindeki ConnectionStrings__TestConnection'dan
    okur. Hedefin KuyumSmartTest oldugunu hem burada hem SQL icinde dogrular; SQL
    ayrica tenant adini da dogrular.

    TENANT SECILMEZ. SQL tenant 1'i ve adini kendi icinde sabitler; burada secilen
    baska bir tenant ekranda sayilir, onaylanir, ama SQL yine 1'i silerdi.

    ONBELLEK. HybridCache bellekte tutuluyor (L2 Redis yok), yani dogrudan SQL ile
    silmek onbellegi dusurmez: gun sonu eski rakamlari gostermeye devam eder.
    Silme bittikten sonra API'yi yeniden baslat.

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
    [switch] $Force,
    [switch] $WhatIfOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$scriptDir = Split-Path -Parent $PSCommandPath
$repoRoot = Split-Path -Parent (Split-Path -Parent $scriptDir)
$envFile = Join-Path $repoRoot 'src/backend/Api/.env'
$sqlFile = Join-Path $scriptDir '06-reset-trading-history.sql'

. (Join-Path $scriptDir '_common.ps1')

$expectedDb = 'KuyumSmartTest'
# 06-reset-trading-history.sql'in sabitledigi tenant. Yalnizca yoklama ve onay metni icin;
# degistirmek SQL'i degistirmez — once oradaki @TenantId ve @ExpectedTenant.
$tenantId = 1

foreach ($f in @($envFile, $sqlFile)) {
    if (-not (Test-Path $f)) { throw "Bulunamadi: $f" }
}

$sqlcmd = Resolve-DemoSqlcmd
$conn = Resolve-DemoConnection -EnvFile $envFile -EnvKeyName 'ConnectionStrings__TestConnection' -ExpectedDb $expectedDb
$auth = if ($conn.User) { @('-U', $conn.User, '-P', $conn.Password) } else { @('-E') }
$common = @('-S', $conn.Server, '-d', $conn.Database) + $auth + @('-C', '-I', '-b', '-l', '60', '-t', '300')

Write-Host ''
Write-Host "  Sunucu       : $($conn.Server)" -ForegroundColor DarkGray
Write-Host "  Veritabani   : $($conn.Database) (TEST)" -ForegroundColor Cyan
Write-Host "  Tenant       : $tenantId" -ForegroundColor Cyan
Write-Host ''

# --- Mevcut durum ------------------------------------------------------------
$probe = @"
SET NOCOUNT ON;
DECLARE @T int = $tenantId;
SELECT 'Tenant                 : ' + ISNULL((SELECT Name FROM Tenants WHERE Id = @T), '(YOK)');
SELECT 'Fisler                 : ' + CAST(COUNT(*) AS varchar(10)) FROM SaleDocuments WHERE TenantId = @T;
SELECT 'Fis faturalari         : ' + CAST(COUNT(*) AS varchar(10)) FROM Invoices WHERE TenantId = @T AND SaleDocumentId IS NOT NULL;
SELECT 'Mal alislari           : ' + CAST(COUNT(*) AS varchar(10)) FROM StockPurchases WHERE TenantId = @T;
SELECT 'Kasa islemleri         : ' + CAST(COUNT(*) AS varchar(10)) FROM VaultTransactions WHERE TenantId = @T;
SELECT 'Kasa hareketleri       : ' + CAST(COUNT(*) AS varchar(10)) FROM VaultMovements WHERE TenantId = @T;
SELECT 'Kasa bakiyeleri        : ' + CAST(COUNT(*) AS varchar(10)) FROM VaultBalances WHERE TenantId = @T;
SELECT 'Cari hareketler        : ' + CAST(COUNT(*) AS varchar(10)) FROM CurrentAccountEntries WHERE TenantId = @T;
SELECT 'Bildirimler            : ' + CAST(COUNT(*) AS varchar(10)) FROM Notifications WHERE TenantId = @T;
SELECT 'Fisle satilmis urun    : ' + CAST(COUNT(*) AS varchar(10)) + ' (rafa donecek)' FROM Products p WHERE p.TenantId = @T AND p.SoldAt IS NOT NULL
    AND EXISTS (SELECT 1 FROM SaleDocumentItems i JOIN SaleDocuments d ON d.Id = i.SaleDocumentId
                WHERE i.ProductId = p.Id AND d.TenantId = @T AND d.CancelledAt IS NULL);
SELECT 'Fissiz satilmis urun   : ' + CAST(COUNT(*) AS varchar(10)) + ' (satilmis kalacak)' FROM Products p WHERE p.TenantId = @T AND p.SoldAt IS NOT NULL
    AND NOT EXISTS (SELECT 1 FROM SaleDocumentItems i JOIN SaleDocuments d ON d.Id = i.SaleDocumentId
                    WHERE i.ProductId = p.Id AND d.TenantId = @T AND d.CancelledAt IS NULL);
SELECT 'Urun (dokunulmaz)      : ' + CAST(COUNT(*) AS varchar(10)) FROM Products WHERE TenantId = @T;
SELECT 'Musteri (dokunulmaz)   : ' + CAST(COUNT(*) AS varchar(10)) FROM Counterparties WHERE TenantId = @T;
SELECT 'Cari hesap (dokunulmaz): ' + CAST(COUNT(*) AS varchar(10)) FROM CurrentAccounts WHERE TenantId = @T;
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
    Write-Host "TEST veritabaninda ('$($conn.Database)') $tenantId numarali tenant'in" -ForegroundColor Red
    Write-Host 'ALIM-SATIM GECMISI TAMAMEN SILINECEK. Geri alinamaz.'                  -ForegroundColor Red
    $answer = Read-Host 'Devam edilsin mi? (evet/hayir)'
    if ($answer -notin @('evet', 'e', 'yes', 'y')) {
        Write-Host 'Iptal edildi.' -ForegroundColor Yellow
        return
    }
    Write-Host ''
}

# --- Calistir ----------------------------------------------------------------
$isGoSqlcmd = Test-DemoGoSqlcmd $sqlcmd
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
