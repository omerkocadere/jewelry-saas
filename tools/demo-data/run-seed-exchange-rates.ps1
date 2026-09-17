<#
.SYNOPSIS
    Test DB'de ExchangeRates tablosunu doldurur.

.DESCRIPTION
    Tabloyu dolduracak saglayici API'si henuz yok. Bos tabloyla urun fiyatlama,
    degerleme ve POS "altin kuru yok" ile duser - yani sifirdan kurulan bir test
    veritabani bu script kosulmadan calismaz. En cok isine yarayacagi an: DB'yi
    yeniden kurdugun an.

    Fiyatlar gercek bir Harem yakalamasindan (2026-05-22T05:41Z). Ons cinsinden
    gelen semboller (XAUUSD / XAUEUR) gram'a ONCEDEN cevrildi - ham konsalardi
    her gram fiyati 31 kat yuksek cikardi ve yine fiyat gibi gorunurdu.
    Ayrintisi 03-seed-exchange-rates.sql basindaki notta.

    Her parite icin tek satir degil 10 satir yazar: okuma yolu anomali tabanini
    son 10 satirdan kuruyor, taban eski bir beslemenin baska fiyat seviyesindeyse
    yeni deger "Anomalous" damgasi yiyip reddediliyor.

    TAZELIK. Yazilan satirlar MaxRateAgeMinutes kadar gecerli
    (appsettings.Development.json'da 1440 dk = 24 saat). Ertesi gun tekrar kos,
    ya da backend'i ayaga kaldir: ExchangeRate:UseDevFeed Development'ta acik ve
    dakikada bir ayni degerleri yaziyor. Bu script onun yerine gecmez, onunden
    gider.

    Baglantiyi src/backend/Api/.env icindeki ConnectionStrings__TestConnection'dan
    okur - elle baglanti dizesi girilmez. Hedefin KuyumSmartTest oldugunu hem
    burada hem SQL icinde ayrica dogrular. Development ortami zaten bu baglantiyi
    kullaniyor (DatabaseServiceExtensions: IsProduction() degilse TestConnection).

.PARAMETER Force
    Onay sorusunu atlar.

.PARAMETER WhatIfOnly
    Hicbir sey yazmaz; yalnizca hedefi ve tablonun mevcut durumunu raporlar.

.EXAMPLE
    .\tools\demo-data\run-seed-exchange-rates.ps1

.EXAMPLE
    .\tools\demo-data\run-seed-exchange-rates.ps1 -WhatIfOnly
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
$sqlFile   = Join-Path $scriptDir '03-seed-exchange-rates.sql'

. (Join-Path (Split-Path -Parent $scriptDir) '_common.ps1')

# Yazmayi bekledigimiz veritabani. SQL dosyasinin icindeki bariyerle ayni isim;
# ikisi birden degismedikce yanlis hedefe gidilmez.
$expectedDb = 'KuyumSmartTest'

foreach ($f in @($envFile, $sqlFile)) {
    if (-not (Test-Path $f)) { throw "Bulunamadi: $f" }
}

# --- sqlcmd + .env icinden test baglantisi -----------------------------------
$sqlcmd = Resolve-ToolSqlcmd
$conn   = Resolve-ToolConnection -EnvFile $envFile -EnvKeyName 'ConnectionStrings__TestConnection' -ExpectedDb $expectedDb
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
SELECT 'Sunucu (UTC)    : ' + CONVERT(varchar(19), SYSUTCDATETIME(), 120);
SELECT 'Toplam satir    : ' + CAST(COUNT(*) AS varchar(12)) FROM ExchangeRates;
SELECT 'Parite sayisi   : ' + CAST(COUNT(DISTINCT CurrencyCode) AS varchar(12)) FROM ExchangeRates;
SELECT 'En taze kayit   : ' + ISNULL(CONVERT(varchar(19), MAX(QueryDate), 120), '-') FROM ExchangeRates;
SELECT 'Son 24 saat     : ' + CAST(COUNT(*) AS varchar(12)) + ' satir'
FROM ExchangeRates WHERE QueryDate >= DATEADD(hour, -24, SYSDATETIMEOFFSET());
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
    Write-Host "TEST veritabaninda ('$database') ExchangeRates tablosuna 9 parite x 10 satir" -ForegroundColor Yellow
    Write-Host 'yazilacak. Ayni paritelerin Harem saglayicili ESKI satirlari once SILINIR'      -ForegroundColor Yellow
    Write-Host '(anomali tabani tamamen bu kosudan gelsin diye). Baska tablo degismez.'         -ForegroundColor Yellow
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
Write-Host '  Backend ayaktaysa SuperAdmin ile GET /api/ExchangeRates/status —'
Write-Host '  dort paritenin de "Valid" ve genel durumun "Healthy" olmasi beklenir.'
Write-Host ''
Write-Host 'Not: yazilan satirlar 24 saat gecerli (MaxRateAgeMinutes=1440).'
Write-Host '     Surekli taze kalmasi icin backend''i ayaga kaldir; Development''ta'
Write-Host '     ExchangeRate:UseDevFeed acik ve dakikada bir ayni degerleri yaziyor.'
