<#
.SYNOPSIS
    Prod tenant 1'de bugunu doldurur: satis + stok girisi.

.DESCRIPTION
    CloneToTenant1 tarihleri kaynaktan birebir kopyalar, yani tenant 1'in "Bugun"
    kartlari yalnizca klonun atildigi gun dolu gelir. Bu script, klonu yeniden
    atmadan bugunu doldurur.

    Nabiz seridi iki ayri seri ciziyor ve ikisinin kaynagi farkli:

      SATIS   SoldAt'tan okunur. Son gunlerin satislarindan gerektigi kadari
              bugune kaydirilir, saatler is saatlerine yayilir, saticilar
              "En cok satan kisi (Bugun)" karti tek adette kalmayacak sekilde
              dagitilir.
      GIRIS   Created'dan okunur — "Eklenen has altin" karti bunu gosteriyor.
              Satisi bugune tasimak bu karti DOLDURMUYOR, o yuzden ayri adim:
              en taze satilmamis stoktan @TodayIntake parca ve en az
              @TodayIntakeGramsMin gram has altin bugune cekilir.

    Satir eklemez, silmez; State, fiyat, gram, ayar, kategori degismez.

    HAVUZ TUKENMEZ. Iki kaynak da sabit bir pencere DEGIL, bir tercih sirasi:
    once "guvenli kusak" (satis 90 gun, giris 30 gun — ikisi de panelin kendi
    sabitlerinden turetildi, orasi bozulmanin sifir oldugu aralik), yetmezse
    daha eskisinden ve en tazeden basliyarak. Yani script aylarca kosulmasa da
    calisir; uzanmak zorunda kalirsa "UYARI:" satiriyla ne kadar uzandigini
    basar. Ilk surumde ikisi de "son 14 gun" penceresiydi ve o pencereyi
    yalnizca onceki kosu dolduruyordu — 14 gun ara verilince kosu tamamen geri
    aliniyordu. Ayrintisi 02-today-tenant1.sql basligindaki "Havuz neden
    pencere degil, tercih sirasi" notunda.

    Baglantiyi src/backend/Api/.env icindeki ConnectionStrings__ProdConnection'dan
    okur — elle baglanti dizesi girilmez. Hedefin KuyumSmart oldugunu hem burada
    hem SQL icinde ayrica dogrular.

    Gun icinde tekrar kosulabilir: sayilar yine hedefte kalir (ustune eklemez,
    eksigi tamamlar), yalnizca saatler o ana kadarki pencereye yeniden yayilir.
    03:00-09:00 yerel arasi kosarsan saatler zorunlu olarak erken cikar (gelecege
    tarih yazilamaz); demo saatinde tekrar kos. 00:00-03:00 yerel arasi ayri bir
    durum: UTC gunu henuz donmedigi icin script sessizce dunku takvim tarihiyle
    TAM bir is gunu yazar (bkz. 02-today-tenant1.sql'deki "Zaman penceresi"
    notu) — yerel saatten bakinca yaniltici ama panelin "Bugun"u acisindan
    dogru. Gercekten bos pencere yalnizca 03:00 civari ~1 dakika surer.

.PARAMETER Force
    Onay sorusunu atlar.

.PARAMETER WhatIfOnly
    Hicbir sey yazmaz; yalnizca hedefi ve tenant 1'in mevcut durumunu raporlar.

.EXAMPLE
    .\tools\demo-data\run-today-tenant1.ps1

.EXAMPLE
    .\tools\demo-data\run-today-tenant1.ps1 -WhatIfOnly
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
$sqlFile   = Join-Path $scriptDir '02-today-tenant1.sql'

. (Join-Path (Split-Path -Parent $scriptDir) '_common.ps1')

# Yazmayi bekledigimiz veritabani. SQL dosyasinin icindeki bariyerle ayni isim;
# ikisi birden degismedikce yanlis hedefe gidilmez. Test DB ayni sunucuda.
$expectedDb = 'KuyumSmart'
$tenantId   = 1

foreach ($f in @($envFile, $sqlFile)) {
    if (-not (Test-Path $f)) { throw "Bulunamadi: $f" }
}

# --- sqlcmd + .env icinden prod baglantisi -----------------------------------
$sqlcmd = Resolve-ToolSqlcmd
$conn   = Resolve-ToolConnection -EnvFile $envFile -EnvKeyName 'ConnectionStrings__ProdConnection' -ExpectedDb $expectedDb
$server   = $conn.Server
$database = $conn.Database
$user     = $conn.User
$password = $conn.Password

$auth = if ($user) { @('-U', $user, '-P', $password) } else { @('-E') }

# -I  QUOTED_IDENTIFIER ON — Products'ta filtreli index var, kapaliyken her UPDATE
#     "Msg 1934" ile duser. Dosya icine SET yazmak coz(e)mez: ayar batch
#     ayristirilirken okunur ve dosya tek batch.
# -b  hata olursa sifirdan farkli don.
$common = @('-S', $server, '-d', $database) + $auth + @('-C', '-I', '-b', '-l', '60', '-t', '300')

Write-Host ''
Write-Host "  Sunucu       : $server"   -ForegroundColor DarkGray
Write-Host "  Veritabani   : $database (PROD)" -ForegroundColor Red
Write-Host "  Tenant       : $tenantId" -ForegroundColor Cyan
Write-Host "  Script       : $(Split-Path -Leaf $sqlFile)" -ForegroundColor DarkGray
Write-Host ''

# --- Mevcut durum ------------------------------------------------------------
# "Bugun" burada da UTC gunudur, yerel takvim gunu DEGIL — 02-today-tenant1.sql'in
# @DayStart'iyla ayni taban (dosyanin basindaki NOT'a bak). Yerel gece yarisi
# kullanmak 00:00-03:00 TR arasi calistirilinca "BUGUNKU" satirlarini gercek
# UTC-bugununun disina, dune ait gibi sayardi.
$probe = @'
SET NOCOUNT ON;
DECLARE @UtcDay date = CAST(SWITCHOFFSET(SYSDATETIMEOFFSET(), '+00:00') AS date);
DECLARE @DayStart datetimeoffset(7) = TODATETIMEOFFSET(CAST(@UtcDay AS datetime2(7)), '+00:00');
SELECT 'Sunucu (TR)     : ' + CONVERT(varchar(19), SWITCHOFFSET(SYSDATETIMEOFFSET(), '+03:00'), 120);
SELECT 'Tenant adi      : ' + Name FROM Tenants WHERE Id = 1;
SELECT 'Urun            : ' + CAST(COUNT(*) AS varchar(12)) FROM Products WHERE TenantId = 1 AND IsDeleted = 0;
SELECT 'Son satis       : ' + ISNULL(CONVERT(varchar(10), MAX(SoldAt), 120), '-')
FROM Products WHERE TenantId = 1 AND IsDeleted = 0 AND SoldAt IS NOT NULL;
SELECT 'BUGUNKU satis   : ' + CAST(COUNT(*) AS varchar(12))
FROM Products WHERE TenantId = 1 AND IsDeleted = 0 AND State = 4
  AND SoldAt >= @DayStart;
SELECT 'Satis havuzu    : ' + CAST(COUNT(*) AS varchar(12)) + ' (guvenli kusak: son 90 gun)'
FROM Products WHERE TenantId = 1 AND IsDeleted = 0 AND State = 4
  AND SoldAt >= DATEADD(day, -90, @DayStart)
  AND SoldAt <  @DayStart;
SELECT 'Giris havuzu    : ' + CAST(COUNT(*) AS varchar(12)) + ' parca / '
     + CAST(CAST(ISNULL(SUM(NetWeight * CASE Purity
             WHEN  8 THEN 0.333 WHEN 10 THEN 0.417 WHEN 14 THEN 0.585
             WHEN 18 THEN 0.750 WHEN 22 THEN 0.916 WHEN 24 THEN 0.999
             ELSE 0 END), 0) AS decimal(10, 2)) AS varchar(14))
     + ' gr (guvenli kusak: son 30 gun)'
FROM Products WHERE TenantId = 1 AND IsDeleted = 0 AND SoldAt IS NULL
  AND PricingMode = 0 AND MetalType = 0 AND Purity IS NOT NULL AND NetWeight IS NOT NULL
  AND Created >= DATEADD(day, -30, @DayStart)
  AND Created <  @DayStart;
SELECT 'BUGUNKU giris   : ' + CAST(COUNT(*) AS varchar(12)) + ' parca / '
     + CAST(CAST(ISNULL(SUM(NetWeight * CASE Purity
             WHEN  8 THEN 0.333 WHEN 10 THEN 0.417 WHEN 14 THEN 0.585
             WHEN 18 THEN 0.750 WHEN 22 THEN 0.916 WHEN 24 THEN 0.999
             ELSE 0 END), 0) AS decimal(10, 2)) AS varchar(14)) + ' gr has altin'
FROM Products WHERE TenantId = 1 AND IsDeleted = 0
  AND Created >= @DayStart
  AND PricingMode = 0 AND MetalType = 0 AND Purity IS NOT NULL;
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
    Write-Host "PROD veritabaninda ('$database') tenant $tenantId'in bugune dusen satis ve"  -ForegroundColor Red
    Write-Host 'stok girisleri yeniden yerlestirilecek. Satir eklenmez/silinmez; yalnizca'     -ForegroundColor Red
    Write-Host 'SoldAt, satici, Created ve LastModified kolonlari degisir. State, fiyat, gram' -ForegroundColor Red
    Write-Host 've kategori durur. Diger tenantlara dokunulmaz.'                               -ForegroundColor Red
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
    Write-Host 'hicbir degisiklik kalmadi, veri kosu oncesindeki halinde.'        -ForegroundColor Red
    exit $code
}

Write-Host 'TAMAM.' -ForegroundColor Green
Write-Host ''
Write-Host 'Onbellek:' -ForegroundColor Yellow
Write-Host '  Dogrudan SQL yazmak CacheTags''i dusurmez, ama beklemek yeterli: en fazla 10 dk'
Write-Host '  (panel istatistikleri 5 dk) sonra kendiliginden tazeleniyor. Backend''i yeniden'
Write-Host '  BASLATMA — prod''da butun tenantlarin onbellegini dusurur.'
Write-Host '  Hemen gormek gerekiyorsa SuperAdmin > Onbellek ekranindan su uc etiketi'
Write-Host '  temizle (diger tenantlara dokunmaz):'
Write-Host '    t:1:tenant-report'
Write-Host '    t:1:sales-report'
Write-Host '    t:1:stores'
