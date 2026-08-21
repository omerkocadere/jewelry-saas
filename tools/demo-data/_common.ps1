<#
.SYNOPSIS
    Ortak sqlcmd / .env yardimcilari.

.DESCRIPTION
    run-*.ps1 betikleri tarafindan dot-source edilir (`. (Join-Path $scriptDir '_common.ps1')`).
    Ikisi de ayni sekilde calisir: sqlcmd'yi bulur, .env'den bir ADO.NET baglanti dizesini okur,
    parcalarina ayirir ve hedef veritabanini dogrular — tek fark hangi .env anahtari ve hangi
    veritabani adinin beklendigi, o yuzden burada parametre olarak aliniyor.
#>
Set-StrictMode -Version Latest

# sqlcmd'nin yolunu dondurur, yoksa firlatir.
function Resolve-DemoSqlcmd {
    $sqlcmd = (Get-Command sqlcmd -ErrorAction SilentlyContinue)?.Source
    if (-not $sqlcmd) {
        throw 'sqlcmd bulunamadi. SQL Server Command Line Utilities kurulu olmali (mssql-tools).'
    }
    return $sqlcmd
}

# .env dosyasindan $KeyName anahtarinin ham degerini okur, yoksa firlatir.
function Get-DemoEnvValue([string] $EnvFile, [string] $KeyName) {
    # UTF8 BOM'lu olabilir; -Raw + Regex ile tek satiri aliyoruz.
    $envText = Get-Content -Path $EnvFile -Raw -Encoding UTF8
    $match = [regex]::Match($envText, "(?m)^$KeyName\s*=\s*(.+?)\s*`$")
    if (-not $match.Success) {
        throw "$KeyName $EnvFile icinde yok."
    }
    return $match.Groups[1].Value.Trim().Trim('"')
}

# ADO.NET baglanti dizesini key/value hashtable'a ayristirir.
function ConvertFrom-DemoConnectionString([string] $ConnectionString) {
    $parts = @{}
    foreach ($kv in $ConnectionString -split ';') {
        # ToLowerInvariant, ToLower DEGIL. Makine Turkce kulturunde 'User Id'.ToLower()
        # 'user ıd' verir (noktasiz i), anahtar eslesmez, betik sessizce Windows kimlik
        # dogrulamasina duser ve "Cannot generate SSPI context" ile olur.
        if ($kv -match '^\s*([^=]+?)\s*=\s*(.*)$') { $parts[$Matches[1].ToLowerInvariant()] = $Matches[2] }
    }
    return $parts
}

# $Keys icindeki ilk dolu degeri dondurur (alternatif anahtar adlari icin), yoksa $null.
function Get-DemoConnectionPart([hashtable] $Parts, [string[]] $Keys) {
    foreach ($k in $Keys) { if ($Parts.ContainsKey($k) -and $Parts[$k]) { return $Parts[$k] } }
    return $null
}

# .env'den $EnvKeyName baglantisini okur, Server/Database/User/Password'a cozer ve hedef
# veritabanini $ExpectedDb ile dogrular — .env yanlis ortami gosteriyorsa burada durur.
function Resolve-DemoConnection([string] $EnvFile, [string] $EnvKeyName, [string] $ExpectedDb) {
    $cs = Get-DemoEnvValue -EnvFile $EnvFile -KeyName $EnvKeyName
    $parts = ConvertFrom-DemoConnectionString $cs

    $server   = Get-DemoConnectionPart $parts @('server', 'data source')
    $database = Get-DemoConnectionPart $parts @('database', 'initial catalog')
    $user     = Get-DemoConnectionPart $parts @('user id', 'uid')
    $password = Get-DemoConnectionPart $parts @('password', 'pwd')

    if (-not $server -or -not $database) { throw 'Baglanti dizesi sunucu/veritabani icermiyor.' }

    if ($database -ne $ExpectedDb) {
        throw "DURDURULDU: $EnvKeyName '$database' veritabanini gosteriyor, '$ExpectedDb' bekleniyordu."
    }

    return [pscustomobject]@{
        Server   = $server
        Database = $database
        User     = $user
        Password = $password
    }
}

# sqlcmd Go tabanli mi (`--version` destekler mi) test eder — klasik ODBC sqlcmd `-f 65001`
# ister, Go tabanli olan `'f': Unknown Option` ile duser ve zaten UTF-8 okur. $LASTEXITCODE'u
# kontrolden sonra temizler ki caller'in kendi sqlcmd cagrilarini yanlislikla basarisiz gostermesin.
function Test-DemoGoSqlcmd([string] $Sqlcmd) {
    $null = & $Sqlcmd '--version' 2>&1
    $isGoSqlcmd = $LASTEXITCODE -eq 0
    $global:LASTEXITCODE = 0
    return $isGoSqlcmd
}
