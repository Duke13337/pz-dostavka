# Run from PowerShell with Docker Desktop and .NET 10 SDK installed.
# Only the short-lived container created below is stopped at the end.
$ErrorActionPreference = 'Stop'
$previousConnection = $env:DELIVERY_TEST_CONNECTION
$previousPassword = $env:POSTGRES_PASSWORD
$container = $null
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $env:POSTGRES_PASSWORD = [guid]::NewGuid().ToString('N')
    $container = docker run --rm -d --tmpfs /var/lib/postgresql/data -p 127.0.0.1::5432 -e POSTGRES_USER=delivery -e POSTGRES_PASSWORD postgres:17-alpine
    if ($LASTEXITCODE -ne 0 -or $container -notmatch '^[0-9a-f]{64}$') {
        throw 'Could not start the temporary database. Check Docker Desktop.'
    }
    $port = (docker port $container 5432/tcp).Split(':')[-1]
    if ($LASTEXITCODE -ne 0 -or $port -notmatch '^\d+$') { throw 'No temporary port.' }
    $env:DELIVERY_TEST_CONNECTION = "Host=127.0.0.1;Port=$port;Username=delivery;Password=$env:POSTGRES_PASSWORD;Database=delivery_test"
    for ($i = 0; $i -lt 60; $i++) {
        docker exec $container pg_isready -h 127.0.0.1 -U delivery -d postgres | Out-Null
        if ($LASTEXITCODE -eq 0) { break }
        Start-Sleep -Seconds 1
    }
    if ($i -eq 60) { throw 'PostgreSQL did not start.' }
    dotnet test Delivery.sln -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Build or tests failed.' }
}
finally {
    if ($container -match '^[0-9a-f]{64}$') { docker stop $container | Out-Null }
    $env:POSTGRES_PASSWORD = $previousPassword
    $env:DELIVERY_TEST_CONNECTION = $previousConnection
    Pop-Location
}
