[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$NoZip,
    [string]$RuntimeVersion = '10.0.10'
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
        '-c', 'Release', '-p:NuGetAudit=false', '--disable-build-servers'
    )
}

Invoke-Native dotnet @(
    'build', (Join-Path $root 'src\SlideIsland.App\SlideIsland.App.csproj'),
    '-c', 'Release', '-p:NuGetAudit=false', '--disable-build-servers'
)

# Assemble a portable folder from the installed .NET runtime. This avoids any
# NuGet download and lets the generated package run without installing .NET.
$dotnetRoot = 'C:\Program Files\dotnet'
$coreDir = Join-Path $dotnetRoot "shared\Microsoft.NETCore.App\$RuntimeVersion"
$desktopDir = Join-Path $dotnetRoot "shared\Microsoft.WindowsDesktop.App\$RuntimeVersion"
$hostFxrDir = Join-Path $dotnetRoot "host\fxr\$RuntimeVersion"
foreach ($required in @($coreDir, $desktopDir, $hostFxrDir, (Join-Path $dotnetRoot 'dotnet.exe'))) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "Required .NET runtime file is missing: $required. Install the .NET 10 Desktop Runtime or pass a matching -RuntimeVersion."
    }
}

$distRoot = Join-Path $root 'dist'
$portable = Join-Path $distRoot 'SlideIsland-portable-win-x64'
if (Test-Path -LiteralPath $portable) {
    Remove-Item -LiteralPath $portable -Recurse -Force
}

$appDir = Join-Path $portable 'app'
$runtimeDir = Join-Path $portable 'runtime'
New-Item -ItemType Directory -Force -Path $appDir, $runtimeDir | Out-Null

$releaseDir = Join-Path $root 'src\SlideIsland.App\bin\Release\net10.0-windows'
Get-ChildItem -LiteralPath $releaseDir -File |
    Where-Object { $_.Extension -ne '.pdb' } |
    Copy-Item -Destination $appDir -Force
Get-ChildItem -LiteralPath $releaseDir -Directory |
    Where-Object { $_.Name -ne 'data' } |
    Copy-Item -Destination $appDir -Recurse -Force
Copy-Item -LiteralPath (Join-Path $root 'src\SlideIsland.App\Assets\app.ico') `
    -Destination (Join-Path $appDir 'app.ico') -Force

# Local runtime layout. DOTNET_ROOT points here when the launcher starts dotnet.
Copy-Item -LiteralPath (Join-Path $dotnetRoot 'dotnet.exe') -Destination $runtimeDir -Force
New-Item -ItemType Directory -Force -Path (Join-Path $runtimeDir 'host\fxr') | Out-Null
Copy-Item -LiteralPath $hostFxrDir -Destination (Join-Path $runtimeDir "host\fxr\$RuntimeVersion") -Recurse -Force
New-Item -ItemType Directory -Force -Path (Join-Path $runtimeDir 'shared\Microsoft.NETCore.App') | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $runtimeDir 'shared\Microsoft.WindowsDesktop.App') | Out-Null
Copy-Item -LiteralPath $coreDir -Destination (Join-Path $runtimeDir "shared\Microsoft.NETCore.App\$RuntimeVersion") -Recurse -Force
Copy-Item -LiteralPath $desktopDir -Destination (Join-Path $runtimeDir "shared\Microsoft.WindowsDesktop.App\$RuntimeVersion") -Recurse -Force
foreach ($licenseFile in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
    $source = Join-Path $dotnetRoot $licenseFile
    if (Test-Path -LiteralPath $source) {
        Copy-Item -LiteralPath $source -Destination $runtimeDir -Force
    }
}

# Native launcher (Rust standard library only; no crates needed).
$launcherExe = Join-Path $portable 'SlideIsland.exe'
Invoke-Native rustc @('-O', '-C', 'strip=symbols', '-o', $launcherExe, (Join-Path $root 'launcher\launcher.rs'))
$launcherPdb = [System.IO.Path]::ChangeExtension($launcherExe, '.pdb')
if (Test-Path -LiteralPath $launcherPdb) {
    Remove-Item -LiteralPath $launcherPdb -Force
}

# Give the launcher the same clock icon as the WPF executable. The app icon has
# several resolutions for taskbar/Alt-Tab; the launcher embedder below uses a
# single 256px version so it can add one RT_ICON resource.
$iconPath = Join-Path $root 'launcher\app-icon-single.ico'
$iconBytes = [System.IO.File]::ReadAllBytes($iconPath)
$iconCount = [BitConverter]::ToUInt16($iconBytes, 4)
if ($iconCount -ne 1) {
    Write-Warning 'Icon resource patching is only implemented for single-image ICO files.'
}
else {
    try {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class SlideIslandIconResource
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr BeginUpdateResource(string fileName, [MarshalAs(UnmanagedType.Bool)] bool deleteExistingResources);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateResource(IntPtr update, IntPtr type, IntPtr name, ushort language, byte[] data, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool EndUpdateResource(IntPtr update, [MarshalAs(UnmanagedType.Bool)] bool discard);
    public static string Add(string exePath, byte[] iconImage, byte[] groupIcon)
    {
        IntPtr update = BeginUpdateResource(exePath, false);
        if (update == IntPtr.Zero) return "BeginUpdateResource failed: " + Marshal.GetLastWin32Error();
        if (!UpdateResource(update, (IntPtr)3, (IntPtr)1, 0, iconImage, (uint)iconImage.Length))
        {
            int error = Marshal.GetLastWin32Error();
            EndUpdateResource(update, true);
            return "UpdateResource(RT_ICON) failed: " + error;
        }
        if (!UpdateResource(update, (IntPtr)14, (IntPtr)1, 0, groupIcon, (uint)groupIcon.Length))
        {
            int error = Marshal.GetLastWin32Error();
            EndUpdateResource(update, true);
            return "UpdateResource(RT_GROUP_ICON) failed: " + error;
        }
        if (!EndUpdateResource(update, false)) return "EndUpdateResource failed: " + Marshal.GetLastWin32Error();
        return null;
    }
}
'@
        $size = [BitConverter]::ToUInt32($iconBytes, 14)
        $offset = [BitConverter]::ToUInt32($iconBytes, 18)
        $image = [byte[]]::new($size)
        [Array]::Copy($iconBytes, $offset, $image, 0, $size)
        $groupStream = [System.IO.MemoryStream]::new()
        $writer = [System.IO.BinaryWriter]::new($groupStream)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]1)
        $writer.Write([byte]$iconBytes[6])
        $writer.Write([byte]$iconBytes[7])
        $writer.Write([byte]$iconBytes[8])
        $writer.Write([byte]0)
        $writer.Write([BitConverter]::ToUInt16($iconBytes, 10))
        $writer.Write([BitConverter]::ToUInt16($iconBytes, 12))
        $writer.Write([uint32]$size)
        $writer.Write([uint16]1)
        $writer.Flush()
        $embedError = [SlideIslandIconResource]::Add($launcherExe, $image, $groupStream.ToArray())
        $writer.Dispose()
        $groupStream.Dispose()
        if ($embedError) {
            Write-Warning "Could not embed the launcher icon: $embedError"
        }
    }
    catch {
        Write-Warning "Could not embed the launcher icon: $($_.Exception.Message)"
    }
}

$readme = Join-Path $root 'README.md'
if (Test-Path -LiteralPath $readme) {
    Copy-Item -LiteralPath $readme -Destination (Join-Path $portable 'README.md') -Force
}
$docs = Join-Path $root 'docs'
if (Test-Path -LiteralPath $docs) {
    Copy-Item -LiteralPath $docs -Destination (Join-Path $portable 'docs') -Recurse -Force
}

$zipPath = Join-Path $distRoot 'SlideIsland-portable-win-x64.zip'
if (-not $NoZip) {
    if (Test-Path -LiteralPath $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }
    # Compress-Archive on Windows PowerShell 5.1 writes backslash separators into
    # ZIP entry names. Build the archive with forward slashes so the portable zip
    # is standard and extracts cleanly with both Windows and other unzip tools.
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $zipStream = [System.IO.File]::Open($zipPath, [System.IO.FileMode]::CreateNew)
    $archive = [System.IO.Compression.ZipArchive]::new(
        $zipStream,
        [System.IO.Compression.ZipArchiveMode]::Create,
        $false)
    try {
        $basePath = (Get-Item -LiteralPath $portable).FullName.TrimEnd('\') + '\'
        foreach ($file in Get-ChildItem -LiteralPath $portable -Recurse -File) {
            $relative = $file.FullName.Substring($basePath.Length).Replace('\', '/')
            $entry = $archive.CreateEntry(
                $relative,
                [System.IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = $file.LastWriteTime
            $input = [System.IO.File]::OpenRead($file.FullName)
            $output = $entry.Open()
            try {
                $input.CopyTo($output)
            }
            finally {
                $output.Dispose()
                $input.Dispose()
            }
        }
    }
    finally {
        $archive.Dispose()
        $zipStream.Dispose()
    }
}

$sizeMb = [math]::Round(((Get-ChildItem -LiteralPath $portable -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host "Portable folder: $portable ($sizeMb MB)" -ForegroundColor Green
if (-not $NoZip) {
    $zipMb = [math]::Round(((Get-Item -LiteralPath $zipPath).Length / 1MB), 1)
    $hash = Get-FileHash -LiteralPath $zipPath -Algorithm SHA256
    Write-Host "Portable zip: $zipPath ($zipMb MB)" -ForegroundColor Green
    Write-Host "SHA256: $($hash.Hash)"
}
