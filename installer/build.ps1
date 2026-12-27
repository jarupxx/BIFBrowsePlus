# BIFBrowsePlus installer build script (run on Windows)
# Requires: .NET 10 SDK, Inno Setup 6.3 or later, including 7.x (ISCC.exe)
# Usage:    pwsh .\installer\build.ps1            (or: powershell -File .\installer\build.ps1)
#           .\installer\build.ps1 -Iscc "D:\Tools\Inno Setup 7\ISCC.exe"
#           .\installer\build.ps1 -PublishDir publish -Tag v0.2.1.1     (CI: package an existing publish folder)

param(
    [string]$Iscc = "",
    # If given, "dotnet publish" is skipped and this folder is packaged as is.
    [string]$PublishDir = "",
    # If given (for example v0.2.1.1 or v0.2.1.1-beta.1), it must match VersionPrefix in the csproj.
    [string]$Tag = ""
)

$ErrorActionPreference = "Stop"
$root    = Split-Path -Parent $PSScriptRoot
$csproj  = Join-Path $root "BIFBrowsePlus\BIFBrowsePlus.csproj"
$script  = Join-Path $PSScriptRoot "BIFBrowsePlus.iss"

# Version comes from VersionPrefix in the csproj (single source of truth)
[xml]$xml = Get-Content -LiteralPath $csproj -Raw
$version = ($xml.Project.PropertyGroup | ForEach-Object { $_.VersionPrefix } | Where-Object { $_ } | Select-Object -First 1)
if (-not $version) { throw "VersionPrefix was not found in $csproj" }
Write-Host "Version: $version"

if ($Tag) {
    $tagVersion = (($Tag -replace '^v', '') -split '-' | Select-Object -First 1)
    if ($tagVersion -ne $version) {
        throw "Tag '$Tag' does not match VersionPrefix '$version' in $csproj"
    }
}

# Locate ISCC.exe
if (-not $Iscc) {
    # Newer major version first (7 before 6); then whatever is on PATH
    $candidates = @()
    foreach ($ver in @("7", "6")) {
        $candidates += (Join-Path $env:ProgramFiles "Inno Setup $ver\ISCC.exe")
        $candidates += (Join-Path ${env:ProgramFiles(x86)} "Inno Setup $ver\ISCC.exe")
        $candidates += (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup $ver\ISCC.exe")
    }
    $Iscc = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if (-not $Iscc) {
        $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
        if ($cmd) { $Iscc = $cmd.Source }
    }
}
if (-not $Iscc -or -not (Test-Path $Iscc)) { throw "ISCC.exe was not found. Install Inno Setup or pass -Iscc." }

if ($PublishDir) {
    $publish = (Resolve-Path -LiteralPath $PublishDir).Path
}
else {
    # Publish (framework-dependent, x64). The .NET 10 Desktop Runtime is required on the target PC.
    $publish = Join-Path $PSScriptRoot "publish"
    if (Test-Path $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }
    dotnet publish $csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=false -o $publish
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
}

# Required files must be present before packaging
foreach ($f in @("BIFBrowsePlus.exe", "BIFBrowsePlus.dll", "BIFBrowsePlus.runtimeconfig.json", "bbpsettings.json.default", "Documents\MinHook-LICENSE.txt", "LICENSE.txt", "BIFBrowsePlusCommandBuilder.exe", "BIFBrowsePlusCommandBuilder.dll", "BIFBrowsePlusCommandBuilder.runtimeconfig.json", "BIFBrowsePlusCommandBuilder.deps.json", "README.ja.md", "README.md")) {
    if (-not (Test-Path (Join-Path $publish $f))) { throw "Missing in publish output: $f" }
}

# Documents (Japanese file names): count by wildcard instead of writing the names here
$docs = @(Get-ChildItem -LiteralPath (Join-Path $publish "Documents") -Filter "BIFBrowsePlus_BIFBrowsePlusCommandBuilder_*.md" -ErrorAction SilentlyContinue)
if ($docs.Count -lt 2) { throw "Missing documents in publish output: Documents\BIFBrowsePlus_BIFBrowsePlusCommandBuilder_*.md (found $($docs.Count), expected 2)" }

# Build the installer
Write-Host "ISCC: $Iscc"
& $Iscc "/DMyAppVersion=$version" "/DPublishDir=$publish" $script
if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }

$setup = Join-Path $PSScriptRoot "Output\BIFBrowsePlus-$version-x64-setup.exe"
$hash  = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash
Write-Host ""
Write-Host "Installer: $setup"
Write-Host "SHA256:    $hash"

# On GitHub Actions, also show the hash on the run summary (needed for the winget manifest)
if ($env:GITHUB_STEP_SUMMARY) {
    "### Installer`n`n- File: ``$(Split-Path -Leaf $setup)```n- SHA256: ``$hash``" | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8
}
