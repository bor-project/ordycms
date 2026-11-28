param(
    [string]$DotnetPath = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$ordyRoot = Split-Path -Parent $PSScriptRoot
$ordyPersistence = Join-Path $ordyRoot 'src/OrdyCMS.Content.Persistence'
$ordyGenerated = Join-Path $ordyPersistence 'Generated'
$ordyStaging = Join-Path ([System.IO.Path]::GetTempPath()) ('ordycms-scaffold-' + [Guid]::NewGuid().ToString('N'))

if ([string]::IsNullOrWhiteSpace($env:ConnectionStrings__Content)) {
    throw 'Set ConnectionStrings__Content before scaffolding the database.'
}

Push-Location $ordyRoot
try {
    & $DotnetPath tool restore
    if ($LASTEXITCODE -ne 0) {
        throw 'EF Core tool restore failed.'
    }

    & $DotnetPath ef dbcontext scaffold 'Name=ConnectionStrings:Content' Npgsql.EntityFrameworkCore.PostgreSQL `
        --project 'src/OrdyCMS.Content.Persistence' `
        --startup-project 'src/OrdyCMS.Api' `
        --schema content `
        --context ContentDbContext `
        --context-dir (Join-Path $ordyStaging 'Context') `
        --output-dir (Join-Path $ordyStaging 'Entities') `
        --namespace OrdyCMS.Content.Persistence.Generated.Entities `
        --context-namespace OrdyCMS.Content.Persistence.Generated.Context `
        --no-onconfiguring
    if ($LASTEXITCODE -ne 0) {
        throw 'Database scaffold failed; existing generated files were preserved.'
    }

    $ordyContext = Join-Path $ordyStaging 'Context/ContentDbContext.cs'
    $ordyEntities = @(Get-ChildItem -LiteralPath (Join-Path $ordyStaging 'Entities') -Filter '*.cs' -File)
    if (-not (Test-Path -LiteralPath $ordyContext) -or $ordyEntities.Count -eq 0) {
        throw 'Scaffold did not produce the content context and entities.'
    }

    $ordyContextText = [System.IO.File]::ReadAllText($ordyContext)
    $ordyContextText = [regex]::Replace(
        $ordyContextText,
        '(?m)^    public ContentDbContext\(',
        "    /// <summary>`n    /// ctor`n    /// </summary>`n    public ContentDbContext("
    )
    [System.IO.File]::WriteAllText($ordyContext, $ordyContextText, [System.Text.UTF8Encoding]::new($false))

    foreach ($ordyDirectoryName in @('Context', 'Entities')) {
        $ordySource = Join-Path $ordyStaging $ordyDirectoryName
        $ordyTarget = Join-Path $ordyGenerated $ordyDirectoryName
        New-Item -ItemType Directory -Path $ordyTarget -Force | Out-Null
        $ordyIncomingFiles = @(Get-ChildItem -LiteralPath $ordySource -Filter '*.cs' -File)
        $ordyIncomingNames = @($ordyIncomingFiles.Name)
        foreach ($ordyExistingFile in @(Get-ChildItem -LiteralPath $ordyTarget -Filter '*.cs' -File)) {
            if ($ordyExistingFile.Name -notin $ordyIncomingNames) {
                Remove-Item -LiteralPath $ordyExistingFile.FullName
            }
        }
        foreach ($ordyIncomingFile in $ordyIncomingFiles) {
            Copy-Item -LiteralPath $ordyIncomingFile.FullName -Destination (Join-Path $ordyTarget $ordyIncomingFile.Name) -Force
        }
    }
}
finally {
    if (Test-Path -LiteralPath $ordyStaging) {
        foreach ($ordyTemporaryFile in @(Get-ChildItem -LiteralPath $ordyStaging -Recurse -File)) {
            Remove-Item -LiteralPath $ordyTemporaryFile.FullName
        }
        foreach ($ordyTemporaryDirectory in @(Get-ChildItem -LiteralPath $ordyStaging -Recurse -Directory | Sort-Object FullName -Descending)) {
            Remove-Item -LiteralPath $ordyTemporaryDirectory.FullName
        }
        Remove-Item -LiteralPath $ordyStaging
    }
    Pop-Location
}
