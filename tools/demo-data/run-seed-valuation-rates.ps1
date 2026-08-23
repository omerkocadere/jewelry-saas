<#
.SYNOPSIS
    Test DB'de TenantScrapRates tablosunu doldurur (hurda milyemi).

.DESCRIPTION
    TenantScrapRates bostken degerleme motoru hurdayi nominal ayarindan
    fiyatliyor - alis ile satis ayni rakam, marj sifir. Bu script o tabloyu
    doldurur.

    SARRAFIYE BURADA YOK. Sarrafiyenin fiyati Harem'den ExchangeRates'e geliyor
    (03 numarali script) ve kuyumcunun marji sifir varsayilanla calisiyor:
    hicbir sey girilmezse ekranda tam piyasa fiyati cikar. Sarrafiye tarafinin
    demo verisine ihtiyaci yok.

    RAKAMLAR YER TUTUCU, piyasa verisi DEGIL. Harem hurda fiyati yayinlamiyor;
    tahtasindaki AYAR22 / AYAR14 satirlari hurdayi degil isleme dahil takiyi
    fiyatliyor ve hurda diye okunursa kuyumcu hurdayi taki fiyatindan satar.
    Asagidakiler makul, kendi icinde tutarli demo degerleridir.

    KALICI DEGIL, BASLANGIC. Kuyumcunun kendi rakamlari geldiginde
    /admin/valuation-settings ekranindan uzerine yazilir.

    Baglantiyi src/backend/Api/.env icindeki ConnectionStrings__TestConnection'dan
    okur. Hedefin KuyumSmartTest oldugunu hem burada hem SQL icinde dogrular.

.PARAMETER Force
    Onay sorusunu atlar.

.PARAMETER WhatIfOnly
    Hicbir sey yazmaz; yalnizca hedefi ve tablolarin mevcut durumunu raporlar.

.EXAMPLE
    .\tools\demo-data\run-seed-valuation-rates.ps1

.EXAMPLE
    .\tools\demo-data\run-seed-valuation-rates.ps1 -WhatIfOnly
#>
[CmdletBinding()]
param(
    [switch] $Force,
    [switch] $WhatIfOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Bu dosya tools/demo-data/ icinde; repo koku iki ust klasor.
$scriptDir = Split-Path -Parent $PSCommandPath
$repoRoot  = Split-Path -Parent (Split-Path -Parent $scriptDir)
$envFile   = Join-Path $repoRoot 'src/backend/Api/.env'
$sqlFile   = Join-Path $scriptDir '04-seed-valuation-rates.sql'

. (Join-Path $scriptDir '_common.ps1')

# Yazmayi bekledigimiz veritabani. SQL dosyasinin icindeki bariyerle ayni isim;
# ikisi birden degismedikce yanlis hedefe gidilmez.
$expectedDb = 'KuyumSmartTest'

foreach ($f in @($envFile, $sqlFile)) {
    if (-not (Test-Path $f)) { throw "Bulunamadi: $f" }
}

# --- sqlcmd + .env icinden test baglantisi -----------------------------------
$sqlcmd = Resolve-DemoSqlcmd
$conn   = Resolve-DemoConnection -EnvFile $envFile -EnvKeyName 'ConnectionStrings__TestConnection' -ExpectedDb $expectedDb
$server   = $conn.Server
$database = $conn.Database
$user     = $conn.User
$password = $conn.Password

$auth = if ($user) { @('-U', $user, '-P', $password) } else { @('-E') }

# -I  QUOTED_IDENTIFIER ON — filtreli index'ler var, kapaliyken yazma "Msg 1934"
#     ile duser.
# -b  hata olursa sifirdan farkli don.
$common = @('-S', $server, '-d', $database) + $auth + @('-C', '-I', '-b', '-l', '60', '-t', '300')

Write-Host ''
Write-Host "  Sunucu       : $server"              -ForegroundColor DarkGray
Write-Host "  Veritabani   : $database (TEST)"     -ForegroundColor Cyan
Write-Host "  Script       : $(Split-Path -Leaf $sqlFile)" -ForegroundColor DarkGray
Write-Host ''

# --- Mevcut durum ------------------------------------------------------------
$probe = @'
SET NOCOUNT ON;
DECLARE @T int = 1;
SELECT 'Hedef tenant    : ' + ISNULL((SELECT Name FROM Tenants WHERE Id = @T), '(YOK)');
SELECT 'Hurda milyemi   : ' + CAST(COUNT(*) AS varchar(12)) + ' satir' FROM TenantScrapRates WHERE TenantId = @T;
SELECT 'Sarrafiye marji : ' + CAST(COUNT(*) AS varchar(12)) + ' satir (bos olmasi normal)' FROM TenantCoinMargins WHERE TenantId = @T;
SELECT 'Sarrafiye kuru  : ' + CAST(COUNT(DISTINCT CurrencyCode) AS varchar(12)) + ' sembol' FROM ExchangeRates WHERE CurrencyCode LIKE '%[_]ESKI' OR CurrencyCode LIKE '%[_]YENI';
SELECT 'Gram altin kuru : ' + ISNULL((
    SELECT TOP 1 CAST(BuyingPrice AS varchar(20)) FROM ExchangeRates
    WHERE CurrencyCode = 'XAU_TRY' ORDER BY QueryDate DESC, Id DESC), '(YOK - once 03 kos)');
'@

Write-Host 'Mevcut durum:' -ForegroundColor Yellow
# Tek dizi olarak splat: yerel komut cagrisinda splattan sonra virgullu liste
# yazmak butun kalani TEK argumana cevirir ve sqlcmd "Unexpected argument" der.
$probeArgs = $common + @('-h', '-1', '-W', '-Q', $probe)
& $sqlcmd @probeArgs
if ($LASTEXITCODE -ne 0) { throw "Baglanti kontrolu basarisiz (cikis $LASTEXITCODE)." }
Write-Host ''

if ($WhatIfOnly) {
    Write-Host 'WhatIfOnly — hicbir sey yazilmadi.' -ForegroundColor Yellow
    return
}

# --- Onay --------------------------------------------------------------------
if (-not $Force) {
    Write-Host "TEST veritabaninda ('$database') 1 numarali tenant icin 11 hurda milyemi" -ForegroundColor Yellow
    Write-Host 'yazilacak. Ayni tenant''in ESKI satirlari once SILINIR.'                    -ForegroundColor Yellow
    Write-Host 'Baska tenant ve baska tablo degismez; sarrafiyeye dokunulmaz.'              -ForegroundColor Yellow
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
$runArgs = $common + $codepage + @('-W', '-s', '|', '-i', $sqlFile)
& $sqlcmd @runArgs
$code = $LASTEXITCODE

Write-Host ''
if ($code -ne 0) {
    Write-Host "BASARISIZ (cikis $code). Script tek transaction icinde calisir —" -ForegroundColor Red
    Write-Host 'hicbir degisiklik kalmadi.'                                       -ForegroundColor Red
    exit $code
}

Write-Host 'TAMAM.' -ForegroundColor Green
Write-Host ''
Write-Host 'Dogrulama:' -ForegroundColor Yellow
Write-Host '  1) /admin/valuation-settings — hurda satirlari dolu gelmeli.'
Write-Host '  2) POS''ta 22 ayar hurda — alis ile satis artik FARKLI olmali.'
Write-Host ''
Write-Host 'Sarrafiye ayri is: fiyati 03 numarali script''in yazdigi kurdan'
Write-Host 'geliyor. Kur eskirse sarrafiye fiyati bos gelir ve satici elle yazar;'
Write-Host 'hurda da ayni sekilde davranir - hicbiri satisi durdurmaz.'
