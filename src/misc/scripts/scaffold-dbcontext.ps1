param(
    [string]$MigrationName,
    [string]$DotnetPath = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$ordyRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$ordyData = Join-Path $ordyRoot 'src/server/OrdyCMS.Data'
$ordyTempRoot = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
$ordyStaging = Join-Path $ordyTempRoot ('ordycms-scaffold-' + [Guid]::NewGuid().ToString('N'))
$ordyBackup = Join-Path $ordyStaging 'Backup'
$ordyUpdated = $false
$ordyKeepBackup = $false
$ordyLanguage = $env:DOTNET_CLI_UI_LANGUAGE
$ordyExternalSnapshots = @()
$ordyRebaseline = -not $PSBoundParameters.ContainsKey('MigrationName')
if ($ordyRebaseline) {
    $MigrationName = 'InitialContent'
}

if ([string]::IsNullOrWhiteSpace($env:ConnectionStrings__Content)) {
    throw 'Set ConnectionStrings__Content before scaffolding the database.'
}
if ($MigrationName -notmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
    throw 'Use an English identifier for MigrationName.'
}

function Get-OrdyModelState {
    $ordyPreviousPreference = $ErrorActionPreference
    $ordyExitCode = 0
    try {
        $ErrorActionPreference = 'Continue'
        $ordyLines = @(& $DotnetPath ef migrations has-pending-model-changes `
            --project 'src/server/OrdyCMS.Data' `
            --startup-project 'src/server/OrdyCMS.Api' `
            --context ContentDbContext `
            --no-build --no-color --prefix-output 2>&1 | ForEach-Object { $_.ToString() })
        $ordyExitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $ordyPreviousPreference
    }
    foreach ($ordyLine in $ordyLines) {
        Write-Host $ordyLine
    }
    if ($ordyExitCode -eq 0) {
        return 'Current'
    }
    $ordyErrors = @($ordyLines | Where-Object { $_ -match '^error:' })
    if ($ordyExitCode -eq 1 -and $ordyErrors.Count -eq 1 -and
        $ordyErrors[0] -match '^error:\s*Changes have been made to the model since the last migration\. Add a new migration\.$') {
        return 'Pending'
    }
    throw 'EF Core model comparison failed.'
}

function Complete-OrdyInitialMigration {
    $ordyFiles = @(Get-ChildItem -LiteralPath (Join-Path $ordyData 'Migrations') -File -Filter '*_InitialContent.cs')
    if ($ordyFiles.Count -ne 1) {
        throw 'EF Core did not create exactly one InitialContent migration.'
    }
    $ordyLines = [System.IO.File]::ReadAllLines($ordyFiles[0].FullName)
    $ordyUp = -1
    $ordyDown = -1
    $ordyIndent = ''
    for ($ordyIndex = 0; $ordyIndex -lt $ordyLines.Length; $ordyIndex++) {
        if ($ordyLines[$ordyIndex] -match '^(\s*)protected override void Up\(MigrationBuilder migrationBuilder\)$') {
            $ordyUp = $ordyIndex
            $ordyIndent = $Matches[1]
        }
        if ($ordyLines[$ordyIndex] -match '^\s*protected override void Down\(MigrationBuilder migrationBuilder\)$') {
            $ordyDown = $ordyIndex
        }
    }
    $ordyUpEnd = -1
    for ($ordyIndex = $ordyDown - 1; $ordyIndex -gt $ordyUp; $ordyIndex--) {
        if ($ordyLines[$ordyIndex] -eq ($ordyIndent + '}')) {
            $ordyUpEnd = $ordyIndex
            break
        }
    }
    $ordyDownEnd = -1
    for ($ordyIndex = $ordyLines.Length - 1; $ordyIndex -gt $ordyDown; $ordyIndex--) {
        if ($ordyLines[$ordyIndex] -eq ($ordyIndent + '}')) {
            $ordyDownEnd = $ordyIndex
            break
        }
    }
    if ($ordyUp -lt 0 -or $ordyDown -lt 0 -or $ordyUpEnd -lt 0 -or $ordyDownEnd -lt 0 -or
        $ordyLines[$ordyDown + 1] -ne ($ordyIndent + '{')) {
        throw 'The generated InitialContent migration has an unsupported layout.'
    }
    $ordyResult = [System.Collections.Generic.List[string]]::new()
    for ($ordyIndex = 0; $ordyIndex -lt $ordyLines.Length; $ordyIndex++) {
        if ($ordyIndex -eq $ordyUpEnd) {
            $ordyResult.Add($ordyIndent + '    global::OrdyCMS.Data.PostgreSql.ContentInitialBehaviorV1.Up(migrationBuilder);')
        }
        if ($ordyIndex -eq $ordyDownEnd) {
            $ordyResult.Add($ordyIndent + '    migrationBuilder.DropSchema(name: "content");')
        }
        $ordyResult.Add($ordyLines[$ordyIndex])
        if ($ordyIndex -eq ($ordyDown + 1)) {
            $ordyResult.Add($ordyIndent + '    global::OrdyCMS.Data.PostgreSql.ContentInitialBehaviorV1.Down(migrationBuilder);')
        }
    }
    [System.IO.File]::WriteAllLines($ordyFiles[0].FullName, $ordyResult, [System.Text.UTF8Encoding]::new($false))
}

function Restore-OrdySources {
    foreach ($ordyDirectoryName in @('Context', 'Entity', 'Migrations')) {
        $ordyTarget = Join-Path $ordyData $ordyDirectoryName
        $ordySaved = Join-Path $ordyBackup $ordyDirectoryName
        New-Item -ItemType Directory -Path $ordyTarget -Force | Out-Null
        foreach ($ordyFile in @(Get-ChildItem -LiteralPath $ordyTarget -Filter '*.cs' -File)) {
            Remove-Item -LiteralPath $ordyFile.FullName
        }
        foreach ($ordyFile in @(Get-ChildItem -LiteralPath $ordySaved -Filter '*.cs' -File)) {
            Copy-Item -LiteralPath $ordyFile.FullName -Destination (Join-Path $ordyTarget $ordyFile.Name) -Force
        }
    }
    foreach ($ordyFile in @(Get-OrdyExternalSnapshots)) {
        $ordyRelative = $ordyFile.FullName.Substring($ordyData.Length + 1)
        if ($ordyRelative -notin $ordyExternalSnapshots) {
            Remove-Item -LiteralPath $ordyFile.FullName
        }
    }
    foreach ($ordyRelative in $ordyExternalSnapshots) {
        $ordyTarget = Join-Path $ordyData $ordyRelative
        New-Item -ItemType Directory -Path (Split-Path -Parent $ordyTarget) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path (Join-Path $ordyBackup 'Snapshots') $ordyRelative) -Destination $ordyTarget -Force
    }
}

function Get-OrdyExternalSnapshots {
    Get-ChildItem -LiteralPath $ordyData -Recurse -File -Filter '*ModelSnapshot.cs' |
        Where-Object {
            $_.FullName -notmatch '[\\/](bin|obj)[\\/]' -and
            $_.DirectoryName -ne (Join-Path $ordyData 'Migrations')
        }
}

Push-Location $ordyRoot
try {
    $env:DOTNET_CLI_UI_LANGUAGE = 'en'
    & $DotnetPath tool restore
    if ($LASTEXITCODE -ne 0) {
        throw 'EF Core tool restore failed.'
    }

    & $DotnetPath ef dbcontext scaffold 'Name=ConnectionStrings:Content' Npgsql.EntityFrameworkCore.PostgreSQL `
        --project 'src/server/OrdyCMS.Data' `
        --startup-project 'src/server/OrdyCMS.Api' `
        --schema content `
        --context ContentDbContext `
        --context-dir (Join-Path $ordyStaging 'Context') `
        --output-dir (Join-Path $ordyStaging 'Entity') `
        --namespace OrdyCMS.Data.Entity `
        --context-namespace OrdyCMS.Data.Context `
        --no-onconfiguring
    if ($LASTEXITCODE -ne 0) {
        throw 'Database scaffold failed; existing sources were preserved.'
    }

    $ordyContext = Join-Path $ordyStaging 'Context/ContentDbContext.cs'
    $ordyEntities = @(Get-ChildItem -LiteralPath (Join-Path $ordyStaging 'Entity') -Filter '*.cs' -File)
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

    foreach ($ordyDirectoryName in @('Context', 'Entity', 'Migrations')) {
        $ordyTarget = Join-Path $ordyData $ordyDirectoryName
        $ordySaved = Join-Path $ordyBackup $ordyDirectoryName
        New-Item -ItemType Directory -Path $ordySaved -Force | Out-Null
        if (Test-Path -LiteralPath $ordyTarget) {
            foreach ($ordyFile in @(Get-ChildItem -LiteralPath $ordyTarget -Filter '*.cs' -File)) {
                Copy-Item -LiteralPath $ordyFile.FullName -Destination (Join-Path $ordySaved $ordyFile.Name)
            }
        }
    }
    foreach ($ordyFile in @(Get-OrdyExternalSnapshots)) {
        $ordyRelative = $ordyFile.FullName.Substring($ordyData.Length + 1)
        $ordyExternalSnapshots += $ordyRelative
        $ordySaved = Join-Path (Join-Path $ordyBackup 'Snapshots') $ordyRelative
        New-Item -ItemType Directory -Path (Split-Path -Parent $ordySaved) -Force | Out-Null
        Copy-Item -LiteralPath $ordyFile.FullName -Destination $ordySaved
    }

    $ordyUpdated = $true
    foreach ($ordyDirectoryName in @('Context', 'Entity')) {
        $ordySource = Join-Path $ordyStaging $ordyDirectoryName
        $ordyTarget = Join-Path $ordyData $ordyDirectoryName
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

    & $DotnetPath build 'src/server/OrdyCMS.Api/OrdyCMS.Api.csproj' --configuration Debug
    if ($LASTEXITCODE -ne 0) {
        throw 'The scaffolded model did not build.'
    }

    if ((Get-OrdyModelState) -eq 'Pending') {
        if ($ordyRebaseline) {
            if ($ordyExternalSnapshots.Count -gt 0) {
                throw 'Move existing model snapshots into Migrations before recreating InitialContent.'
            }
            foreach ($ordyFile in @(Get-ChildItem -LiteralPath (Join-Path $ordyData 'Migrations') -File -Filter '*.cs')) {
                Remove-Item -LiteralPath $ordyFile.FullName
            }
            & $DotnetPath build 'src/server/OrdyCMS.Api/OrdyCMS.Api.csproj' --configuration Debug
            if ($LASTEXITCODE -ne 0) {
                throw 'The model did not build after removing the previous baseline.'
            }
        }
        & $DotnetPath ef migrations add $MigrationName `
            --project 'src/server/OrdyCMS.Data' `
            --startup-project 'src/server/OrdyCMS.Api' `
            --context ContentDbContext `
            --output-dir Migrations `
            --no-build
        if ($LASTEXITCODE -ne 0) {
            throw 'Content migration creation failed.'
        }
        if (-not (Test-Path -LiteralPath (Join-Path $ordyData 'Migrations/ContentDbContextModelSnapshot.cs'))) {
            throw 'EF Core did not create the model snapshot in Migrations.'
        }
        foreach ($ordyFile in @(Get-OrdyExternalSnapshots)) {
            $ordyRelative = $ordyFile.FullName.Substring($ordyData.Length + 1)
            if ($ordyRelative -notin $ordyExternalSnapshots) {
                throw ('EF Core created a model snapshot outside Migrations: ' + $ordyRelative)
            }
        }
        if ($ordyRebaseline) {
            Complete-OrdyInitialMigration
        }
        & $DotnetPath build 'src/server/OrdyCMS.Api/OrdyCMS.Api.csproj' --configuration Debug
        if ($LASTEXITCODE -ne 0) {
            throw 'The generated migration did not build.'
        }
        if ((Get-OrdyModelState) -ne 'Current') {
            throw 'The generated migration did not capture the model changes.'
        }
    }
    $ordyUpdated = $false
}
catch {
    $ordyFailure = $_
    if ($ordyUpdated) {
        try {
            Restore-OrdySources
            Write-Warning 'Scaffold and migration changes were rolled back.'
        }
        catch {
            $ordyKeepBackup = $true
            throw ('Source restoration failed. Restore the C# files from ' + $ordyBackup + '. ' + $_.Exception.Message)
        }
    }
    throw $ordyFailure
}
finally {
    $env:DOTNET_CLI_UI_LANGUAGE = $ordyLanguage
    if (-not $ordyKeepBackup -and (Test-Path -LiteralPath $ordyStaging)) {
        $ordyResolvedStaging = [System.IO.Path]::GetFullPath($ordyStaging)
        if (-not $ordyResolvedStaging.StartsWith($ordyTempRoot, [StringComparison]::OrdinalIgnoreCase) -or
            (Split-Path -Leaf $ordyResolvedStaging) -notlike 'ordycms-scaffold-*') {
            throw 'Temporary directory is outside the scaffold workspace.'
        }
        Remove-Item -LiteralPath $ordyResolvedStaging -Recurse -Force
    }
    Pop-Location
}
