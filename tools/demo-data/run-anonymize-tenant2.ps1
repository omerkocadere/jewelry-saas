<#
.SYNOPSIS
    Test DB'deki tenant 2'yi dokümantasyon ekran görüntüleri için hazırlar.

.DESCRIPTION
    Prod'dan test'e yeni bir yedek aldıktan sonra bunu çalıştır. Gerçek kimliği
    siler (kişi adları, satıcı snapshot'ları, tenant ve mağaza adları, e-postalar)
    ve satış/stok tarihlerini 2025 Ocak'tan bugüne mevsimsel olarak yayar.

    Bağlantıyı src/backend/Api/.env içindeki ConnectionStrings__TestConnection'dan
    okur — elle bağlantı dizesi girilmez, yanlış veritabanına yazma yolu böyle
    kapanır. Hedefin KuyumSmartTest olduğunu hem burada hem SQL içinde ayrıca
    doğrular.

.PARAMETER Force
    Onay sorusunu atlar. CI veya tekrar tekrar koşarken.

.PARAMETER WhatIfOnly
    Hiçbir şey yazmaz; sadece hedefi ve mevcut durumu raporlar.

.EXAMPLE
    .\tools\demo-data\run-anonymize-tenant2.ps1

.EXAMPLE
    .\tools\demo-data\run-anonymize-tenant2.ps1 -Force
#>
[CmdletBinding()]
param(
    [switch] $Force,
    [switch] $WhatIfOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Bu dosya tools/demo-data/ içinde; repo kökü iki üst klasör.
$scriptDir = Split-Path -Parent $PSCommandPath
$repoRoot  = Split-Path -Parent (Split-Path -Parent $scriptDir)
$envFile   = Join-Path $repoRoot 'src/backend/Api/.env'
$sqlFile   = Join-Path $scriptDir '01-anonymize-tenant2.sql'

. (Join-Path (Split-Path -Parent $scriptDir) '_common.ps1')

# Yazmayı beklediğimiz veritabanı. SQL dosyasının içindeki bariyerle aynı isim;
# ikisi birden değişmedikçe yanlış hedefe gidilmez.
$expectedDb = 'KuyumSmartTest'

foreach ($f in @($envFile, $sqlFile)) {
    if (-not (Test-Path $f)) { throw "Bulunamadi: $f" }
}

# --- sqlcmd + .env icinden test baglantisi ------------------------------------
$sqlcmd = Resolve-ToolSqlcmd
$conn   = Resolve-ToolConnection -EnvFile $envFile -EnvKeyName 'ConnectionStrings__TestConnection' -ExpectedDb $expectedDb
$server   = $conn.Server
$database = $conn.Database
$user     = $conn.User
$password = $conn.Password

$auth = if ($user) { @('-U', $user, '-P', $password) } else { @('-E') }

# -I  QUOTED_IDENTIFIER ON — Products'ta filtreli index var, kapaliyken her
#     UPDATE "Msg 1934" ile duser. Dosya icine SET yazmak coz(e)mez: ayar batch
#     ayristirilirken okunur ve dosya tek batch.
# -b  hata olursa sifirdan farkli don.
# -f  dosya UTF-8.
$common = @('-S', $server, '-d', $database) + $auth + @('-C', '-I', '-b', '-l', '60', '-t', '900')

Write-Host ''
Write-Host "  Sunucu       : $server"          -ForegroundColor DarkGray
Write-Host "  Veritabani   : $database"        -ForegroundColor Cyan
Write-Host "  Script       : $(Split-Path -Leaf $sqlFile)" -ForegroundColor DarkGray
Write-Host ''

# --- Mevcut durum ------------------------------------------------------------
$probe = @'
SET NOCOUNT ON;
SELECT 'Tenant adi      : ' + Name FROM Tenants WHERE Id = 2;
SELECT 'Urun            : ' + CAST(COUNT(*) AS varchar(12)) FROM Products WHERE TenantId = 2;
SELECT 'Satis tarihleri : ' + ISNULL(CONVERT(varchar(10), MIN(SoldAt), 120), '-')
     + ' .. ' + ISNULL(CONVERT(varchar(10), MAX(SoldAt), 120), '-')
FROM Products WHERE TenantId = 2 AND SoldAt IS NOT NULL;
SELECT 'Kullanici       : ' + CAST(COUNT(*) AS varchar(12)) FROM AspNetUsers WHERE TenantId = 2;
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
    Write-Host "'$database' uzerinde tenant 2 kalici olarak degistirilecek." -ForegroundColor Red
    Write-Host 'Geri alinamaz — geri donus yolu prod''dan yeni bir yedek almaktir.' -ForegroundColor Red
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
    Write-Host 'hicbir degisiklik kalmadi, veri koşu oncesindeki halinde.'        -ForegroundColor Red
    exit $code
}

Write-Host 'TAMAM.' -ForegroundColor Green
Write-Host ''
Write-Host 'Sonraki adimlar:' -ForegroundColor Yellow
Write-Host '  - Yukaridaki listede yeni giris e-postalari var; sifreler degismedi.'
Write-Host '  - .claude/settings.local.json icindeki KUYUMSMART_TEST_EMAIL tenant 2''ye'
Write-Host '    isaret ediyorsa guncelle.'
Write-Host '  - Backend rapor sorgularini onbellege aliyor ve dogrudan SQL yazmak onbellegi'
Write-Host '    dusurmez. Beklersen en fazla 10 dk icinde tazelenir (L1 in-process TTL);'
Write-Host '    hemen gormek istersen backend''i yeniden baslat.'

# Turkce karakterler konsolda bozuk gorunebilir (kod sayfasi); veritabaninda dogru.
