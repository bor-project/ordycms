param(
    [string]$DotnetPath = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$ordyRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))

if ([string]::IsNullOrWhiteSpace($env:ConnectionStrings__Content)) {
    throw 'Set ConnectionStrings__Content before running database migrations.'
}

Push-Location $ordyRoot
try {
    & $DotnetPath tool restore
    if ($LASTEXITCODE -ne 0) {
        throw 'EF Core tool restore failed.'
    }

    & $DotnetPath ef database update `
        --project 'src/server/OrdyCMS.Data' `
        --startup-project 'src/server/OrdyCMS.Api' `
        --context ContentDbContext
    if ($LASTEXITCODE -ne 0) {
        throw 'Database migration failed.'
    }
    & $DotnetPath ef database update `
        --project 'src/server/OrdyCMS.Data' `
        --startup-project 'src/server/OrdyCMS.Api' `
        --context MediaDbContext
    if ($LASTEXITCODE -ne 0) {
        throw 'Media migration failed.'
    }
}
finally {
    Pop-Location
}
