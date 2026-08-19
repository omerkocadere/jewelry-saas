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
    .\tools\demo-data\run-anonymize.ps1

.EXAMPLE
    .\tools\demo-data\run-anonymize.ps1 -Force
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

# Yazmayı beklediğimiz veritabanı. SQL dosyasının içindeki bariyerle aynı isim;
# ikisi birden değişmedikçe yanlış hedefe gidilmez.
$expectedDb = 'KuyumSmartTest'

foreach ($f in @($envFile, $sqlFile)) {
    if (-not (Test-Path $f)) { throw "Bulunamadi: $f" }
}

# --- sqlcmd ------------------------------------------------------------------
$sqlcmd = (Get-Command sqlcmd -ErrorAction SilentlyContinue)?.Source
if (-not $sqlcmd) {
    throw 'sqlcmd bulunamadi. SQL Server Command Line Utilities kurulu olmali (mssql-tools).'
}

# --- .env icinden test baglantisi -------------------------------------------
# UTF8 BOM'lu olabilir; -Raw + Regex ile tek satiri aliyoruz.
$envText = Get-Content -Path $envFile -Raw -Encoding UTF8
$match   = [regex]::Match($envText, '(?m)^ConnectionStrings__TestConnection\s*=\s*(.+?)\s*$')
if (-not $match.Success) {
    throw "ConnectionStrings__TestConnection $envFile icinde yok."
}

$cs = $match.Groups[1].Value.Trim().Trim('"')
$parts = @{}
foreach ($kv in $cs -split ';') {
    # ToLowerInvariant, ToLower DEGIL. Makine Turkce kulturunde: 'User Id'.ToLower()
    # 'user id' degil 'user ıd' verir (noktasiz i), anahtar eslesmez, betik sessizce
    # Windows kimlik dogrulamasina duser ve "Cannot generate SSPI context" ile olur.
    if ($kv -match '^\s*([^=]+?)\s*=\s*(.*)$') { $parts[$Matches[1].ToLowerInvariant()] = $Matches[2] }
}

function Get-Part([string[]] $keys) {
    foreach ($k in $keys) { if ($parts.ContainsKey($k) -and $parts[$k]) { return $parts[$k] } }
    return $null
}

$server   = Get-Part @('server', 'data source')
$database = Get-Part @('database', 'initial catalog')
$user     = Get-Part @('user id', 'uid')
$password = Get-Part @('password', 'pwd')

if (-not $server -or -not $database) { throw 'Baglanti dizesi sunucu/veritabani icermiyor.' }

# Asil koruma. .env'de TestConnection prod'a cevrilmisse burada durur.
if ($database -ne $expectedDb) {
    throw "DURDURULDU: TestConnection '$database' veritabanini gosteriyor, '$expectedDb' bekleniyordu."
}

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
# `-f 65001` yalnizca klasik ODBC sqlcmd icin. Go tabanli sqlcmd (`sqlcmd` v1.x, `--version`
# destekler) `-f`'i hic tanimiyor ve `'f': Unknown Option` ile duser; girdiyi zaten UTF-8 okudugu
# icin bayraga ihtiyaci da yok — olcduk, `ÇĞİÖŞÜ` bayraksiz bozulmadan gidip geliyor.
$null = & $sqlcmd '--version' 2>&1
$isGoSqlcmd = $LASTEXITCODE -eq 0
$global:LASTEXITCODE = 0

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
Write-Host '  - Backend rapor sorgularini onbellege aliyor. Dogrudan SQL yazmak onbellegi'
Write-Host '    dusurmez — ekranda eski degerler gorursen backend''i yeniden baslat.'

# Turkce karakterler konsolda bozuk gorunebilir (kod sayfasi); veritabaninda dogru.
