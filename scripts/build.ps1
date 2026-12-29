[CmdletBinding()]
param(
    [switch]$SkipTests,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$cache = Join-Path $root '.build-cache'
$env:DOTNET_CLI_HOME = Join-Path $cache 'dotnet-home'
$env:NUGET_PACKAGES = Join-Path $cache 'nuget-packages'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

New-Item -ItemType Directory -Force -Path $cache | Out-Null

function Invoke-Native {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [Parameter(Mandatory = $true)][string[]]$Arguments
    )

    # Windows PowerShell 5.1 turns native stderr (for example a harmless .NET
    # workload notice) into a terminating error when ErrorActionPreference is
    # Stop. Collect output under Continue and decide by the real exit code.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $FilePath @Arguments 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
    }

    $output | ForEach-Object { Write-Host $_ }
    if ($exitCode -ne 0) {
        throw "$FilePath failed with exit code $exitCode."
    }
}

if (-not $SkipTests) {
    Invoke-Native dotnet @(
        'run', '--project', (Join-Path $root 'tests\SlideIsland.Tests\SlideIsland.Tests.csproj'),
        '-c', $Configuration, '-p:NuGetAudit=false', '--disable-build-servers'
    )
}

Invoke-Native dotnet @(
    'build', (Join-Path $root 'src\SlideIsland.App\SlideIsland.App.csproj'),
    '-c', $Configuration, '-p:NuGetAudit=false', '--disable-build-servers'
)

Write-Host "Build completed: $Configuration" -ForegroundColor Green
