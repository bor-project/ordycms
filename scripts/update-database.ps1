param(
    [string]$DotnetPath = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$ordyRoot = Split-Path -Parent $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($env:ConnectionStrings__Content)) {
    throw 'Set ConnectionStrings__Content before running database migrations.'
}

Push-Location $ordyRoot
try {
    & $DotnetPath run --project 'src/OrdyCMS.Content.Migrator'
    if ($LASTEXITCODE -ne 0) {
        throw 'Database migration failed.'
    }
}
finally {
    Pop-Location
}
