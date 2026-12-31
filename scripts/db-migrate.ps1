# Applies pending migrations to the local development database. Stop the API first: it locks the files that are built.
# The connection for sm_migrator comes from user-secrets (ConnectionStrings:Migrator).
# -List only shows the migrations and changes nothing.
param([switch]$List)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$name = 'ConnectionStrings:Migrator = '
$line = dotnet user-secrets --project backend/src/protectZ.api list | Where-Object { $_.StartsWith($name) }
if (-not $line) { throw 'Set ConnectionStrings:Migrator with dotnet user-secrets first. See README.md.' }
$previous = $env:ConnectionStrings__Database
$env:ConnectionStrings__Database = $line.Substring($name.Length)
try {
    dotnet tool restore | Out-Null
    $command = if ($List) { 'migrations', 'list' } else { 'database', 'update' }
    dotnet ef @command --context ProtectZDbContext --project backend/src/protectZ.application --startup-project backend/src/protectZ.api
    if ($LASTEXITCODE -ne 0) { throw 'dotnet ef failed. If a file is in use, stop the API and try again.' }
}
finally { $env:ConnectionStrings__Database = $previous }
