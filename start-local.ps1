param(
    [string]$PostgresBin = 'C:/Program Files/PostgreSQL/17/bin',
    [string]$PostgresData = (Join-Path ([Environment]::GetFolderPath('UserProfile')) 'Downloads/oto19/oto19/.postgres-data')
)

$ErrorActionPreference = 'Stop'
$ready = Join-Path $PostgresBin 'pg_isready.exe'
$control = Join-Path $PostgresBin 'pg_ctl.exe'
if (!(Test-Path -LiteralPath $ready) -or !(Test-Path -LiteralPath $control)) {
    throw 'PostgreSQL 17 bulunamadı. PostgreSQL bin klasörünü -PostgresBin ile belirtin.'
}

& $ready -h 127.0.0.1 -p 55433 -t 2 -q
if ($LASTEXITCODE -ne 0) {
    if (!(Test-Path -LiteralPath (Join-Path $PostgresData 'PG_VERSION'))) {
        throw 'Oto19 veri klasörü bulunamadı. Klasörü -PostgresData ile belirtin.'
    }
    $log = Join-Path ([IO.Path]::GetTempPath()) 'oto19web-postgres.log'
    & $control -D $PostgresData -l $log -o '-h 127.0.0.1 -p 55433' -t 20 -w start
    if ($LASTEXITCODE -ne 0) { throw "PostgreSQL başlatılamadı. Günlük dosyası $log" }
}

& dotnet run --project (Join-Path $PSScriptRoot 'oto19web.csproj') --launch-profile http
exit $LASTEXITCODE
