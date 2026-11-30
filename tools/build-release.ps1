#Requires -Version 5.1
<#
.SYNOPSIS
  Production release build of Artillery3D (Godot 4.7 .NET).
.DESCRIPTION
  Builds the solution in Release, runs the core tests, exports a self-contained
  build with Godot (bundled .NET runtime) into artifacts/ at the repo root.
  Targets Windows x64 (default), Linux x64 or macOS arm64; macOS has to be built on a Mac.
  Needs: .NET SDK 9.0.200+, Godot 4.7 .NET editor, Godot 4.7 .NET export templates.
  Godot is found via -GodotPath, $env:GODOT, tools/godot.path, or the default M:\ install.
.PARAMETER SkipTests   Skip dotnet test.
.PARAMETER Zip         Windows only: also create Artillery3D-<commit>-win64.zip.
.PARAMETER Platform    windows (default), linux or macos.
.PARAMETER Version     X.Y.Z[-pre], written into the executable's version fields.
.EXAMPLE
  .\tools\build-release.ps1 -Zip
#>
[CmdletBinding()]
param(
    [string] $GodotPath = "",
    [string] $OutputDir = "artifacts",
    [switch] $SkipTests,
    [switch] $Zip,
    [ValidateSet("windows", "linux", "macos")]
    [string] $Platform = "windows",
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')]
    [string] $Version = "0.0.0"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$Root      = Split-Path -Parent $PSScriptRoot
$Project   = Join-Path $Root "game"
$Solution  = Join-Path $Root "Artillery3D.slnx"
$Tests     = Join-Path $Root "tests/Artillery.Core.Tests"
$Out       = Join-Path $Root $OutputDir
$PresetCfg = Join-Path $Project "export_presets.cfg"
$GodotSln  = Join-Path $Project "Artillery3D.sln"

$Preset, $ExportName, $ExeName, $Template, $Arch = switch ($Platform) {
    "windows" { "Windows Desktop", "Artillery3D.exe", "Artillery3D.exe", "windows_release_x86_64.exe", "x86_64" }
    "linux"   { "Linux", "Artillery3D.x86_64", "Artillery3D.x86_64", "linux_release.x86_64", "x86_64" }
    "macos"   { "macOS", "Artillery3D.zip", "Artillery3D.app/Contents/MacOS/Artillery3D", "macos.zip", "arm64" }
}
$ExePath = Join-Path $Out $ExeName
$Numeric = $Version.Split("-")[0]

function Step([string] $m) { Write-Host "`n==> $m" -ForegroundColor Cyan }
function Ok([string] $m)   { Write-Host "    $m" -ForegroundColor Green }

function Resolve-Godot {
    $c = @()
    if ($GodotPath) { $c += $GodotPath }
    if ($env:GODOT) { $c += $env:GODOT }
    $pf = Join-Path $PSScriptRoot "godot.path"
    if (Test-Path $pf) {
        $l = Get-Content $pf | Where-Object { $_ -and -not $_.StartsWith("#") } | Select-Object -First 1
        if ($l) { $c += $l.Trim() }
    }
    $c += "M:\Godot_v4.7-stable_mono_win64"
    foreach ($p in $c) {
        $p = $p.Trim('"')
        if (-not (Test-Path -LiteralPath $p)) { continue }
        if ((Get-Item -LiteralPath $p).PSIsContainer) {
            $exe = Join-Path $p "Godot_v4.7-stable_mono_win64_console.exe"
            if (-not (Test-Path $exe)) { $exe = Join-Path $p "Godot_v4.7-stable_mono_win64.exe" }
            if (Test-Path $exe) { return $exe }
        } else { return $p }
    }
    throw "Godot 4.7 .NET not found. Put its folder in tools\godot.path, or set `$env:GODOT / -GodotPath."
}

# Where this machine's Godot keeps its export templates.
function Get-TemplateRoot {
    if ($env:OS -eq "Windows_NT") { return Join-Path $env:APPDATA "Godot/export_templates" }
    if ((uname) -eq "Darwin") { return Join-Path $HOME "Library/Application Support/Godot/export_templates" }
    return Join-Path $HOME ".local/share/godot/export_templates"
}

# The official macOS template only ships a universal binary, and Godot looks for one named after the
# preset's architecture. Cut the arm64 slice out of it, so no Intel code gets shipped.
function New-Arm64Template([string] $universalZip) {
    $work = Join-Path ([IO.Path]::GetTempPath()) "artillery3d-template"
    if (Test-Path $work) { Remove-Item $work -Recurse -Force }
    New-Item -ItemType Directory $work | Out-Null
    $zip = Join-Path $work "macos.zip"
    Copy-Item -LiteralPath $universalZip $zip
    $bin = "macos_template.app/Contents/MacOS/godot_macos_release"
    unzip -q $zip "$bin.universal" -d $work
    if ($LASTEXITCODE -ne 0) { throw "no universal binary in $universalZip" }
    lipo (Join-Path $work "$bin.universal") -thin arm64 -output (Join-Path $work "$bin.arm64")
    if ($LASTEXITCODE -ne 0) { throw "lipo failed" }
    Push-Location $work
    try { zip -q $zip "$bin.arm64" } finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) { throw "could not add the arm64 binary to the template" }
    return $zip
}

function Get-PresetOptions {
    switch ($Platform) {
        "windows" { return @"
debug/export_console_wrapper=0
binary_format/embed_pck=false
texture_format/s3tc_bptc=true
texture_format/etc2_astc=false
codesign/enable=false
application/modify_resources=true
application/icon=""
application/company_name="High Oak Games Studio"
application/product_name="Artillery3D"
application/file_description="Artillery3D"
application/file_version="$Numeric.0"
application/product_version="$Numeric.0"
application/copyright=""
ssh_remote_deploy/enabled=false
"@ }
        "linux" { return @"
debug/export_console_wrapper=0
binary_format/embed_pck=false
texture_format/s3tc_bptc=true
texture_format/etc2_astc=false
ssh_remote_deploy/enabled=false
"@ }
        # codesign 1 = Godot's built-in ad-hoc signature (no Apple account); the entitlements let the .NET JIT run.
        "macos" { return @"
export/distribution_type=0
application/bundle_identifier="com.github.floriankraemer.artillery3d"
application/short_version="$Numeric"
application/version="$Numeric"
codesign/codesign=1
codesign/entitlements/allow_jit_code_execution=true
codesign/entitlements/allow_unsigned_executable_memory=true
codesign/entitlements/disable_library_validation=true
notarization/notarization=0
"@ }
    }
}

Step "Artillery3D $Version production build ($Platform $Arch)"

Step "Checking tools"
$sdk = (& dotnet --list-sdks | Where-Object { [version]($_ -split '[ -]')[0] -ge [version]"9.0.200" } | Select-Object -Last 1)
if (-not $sdk) { throw ".NET SDK 9.0.200+ required (the solution is a .slnx)." }
Ok ".NET SDK $sdk"
$godot = Resolve-Godot
Ok $godot
$tpl = Get-TemplateRoot
$tplDir = Get-ChildItem $tpl -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^4\.7.*mono' } | Select-Object -First 1
if (-not $tplDir -or -not (Test-Path (Join-Path $tplDir.FullName $Template))) {
    throw "Godot 4.7 .NET export template $Template missing in $tpl (Editor > Manage Export Templates)."
}
Ok "Export templates $($tplDir.Name)"

Step "Building solution (Release)"
dotnet build $Solution -c Release --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

if (-not $SkipTests) {
    Step "Running core tests"
    dotnet test $Tests -c Release --nologo -v minimal --no-build
    if ($LASTEXITCODE -ne 0) { throw "tests failed" }
}

$customTemplate = ""
if ($Platform -eq "macos") { $customTemplate = New-Arm64Template (Join-Path $tplDir.FullName $Template) }

Step "Writing export preset"
if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
New-Item -ItemType Directory $Out -Force | Out-Null
$rel = "../$OutputDir/$ExportName"
$cfg = @"
[preset.0]

name="$Preset"
platform="$Preset"
runnable=true
advanced_options=false
dedicated_server=false
custom_features=""
export_filter="all_resources"
include_filter=""
exclude_filter="export_presets.cfg, *.md"
export_path="$rel"
encryption_include_filters=""
encryption_exclude_filters=""
encrypt_pck=false
encrypt_directory=false
script_export_mode=2

[preset.0.options]

custom_template/debug=""
custom_template/release="$customTemplate"
binary_format/architecture="$Arch"
$(Get-PresetOptions)
dotnet/include_scripts_content=false
dotnet/include_debug_symbols=false
dotnet/embed_build_outputs=false
"@
# Godot's ConfigFile rejects a UTF-8 BOM.
[System.IO.File]::WriteAllText($PresetCfg, $cfg, (New-Object System.Text.UTF8Encoding($false)))

# Godot's C# export looks for game/Artillery3D.sln; the repo uses .slnx, so make a throwaway one.
if (-not (Test-Path $GodotSln)) {
    dotnet new sln --format sln -n Artillery3D -o $Project --force | Out-Null
    dotnet sln $GodotSln add (Join-Path $Project "Artillery3D.csproj") | Out-Null
}

try {
    Step "Exporting release build (self-contained .NET)"
    # first run imports assets so the export sees them
    & $godot --headless --path $Project --import 2>&1 | Out-Null
    & $godot --headless --path $Project --export-release $Preset $rel
    if ($LASTEXITCODE -ne 0) { throw "Godot export failed (exit $LASTEXITCODE)" }
}
finally {
    Remove-Item $PresetCfg, $GodotSln -Force -ErrorAction SilentlyContinue
}

if ($Platform -eq "macos") {
    # ditto keeps the executable bits and the signature, Expand-Archive does not.
    $appZip = Join-Path $Out $ExportName
    ditto -x -k $appZip $Out
    if ($LASTEXITCODE -ne 0) { throw "could not unpack $appZip" }
    Remove-Item $appZip
}
if (-not (Test-Path $ExePath)) { throw "Export did not produce $ExePath" }

# The GPL and the licenses of the bundled engine and runtime travel with every build. On macOS they go
# inside the app, because that is all a user copies, and before signing, because signing seals the contents.
$licenseDir = if ($Platform -eq "macos") { Join-Path $Out "Artillery3D.app/Contents/Resources" } else { $Out }
Copy-Item (Join-Path $Root "LICENSE") $licenseDir
Copy-Item (Join-Path $Root "licenses") $licenseDir -Recurse

Step "Verifying"
$files = Get-ChildItem $Out -Recurse -File
Ok "$ExeName ($([math]::Round((Get-Item $ExePath).Length / 1MB, 1)) MB)"
if ($Platform -eq "macos") {
    $archs = (lipo -archs $ExePath) -join " "
    if ($archs.Trim() -ne "arm64") { throw "expected an arm64-only executable, got: $archs" }
    # The kernel kills the app at launch with Godot's built-in signature, so sign again with Apple's tool.
    codesign --force --deep --sign - (Join-Path $Out "Artillery3D.app")
    if ($LASTEXITCODE -ne 0) { throw "ad-hoc signing failed" }
    codesign --verify --deep --strict --verbose=2 (Join-Path $Out "Artillery3D.app")
    if ($LASTEXITCODE -ne 0) { throw "app signature is invalid" }
} else {
    if (-not (Get-ChildItem $Out -Directory -Filter "data_*")) { throw "No data_* folder: .NET runtime not bundled." }
    if (-not (Test-Path (Join-Path $Out "Artillery3D.pck"))) { throw "Artillery3D.pck missing." }
}

$commit = "unknown"
try { $commit = (git -C $Root rev-parse --short HEAD 2>$null).Trim() } catch {}
@{ product = "Artillery3D"; version = $Version; platform = "$Platform $Arch"; builtAt = (Get-Date).ToUniversalTime().ToString("o"); gitCommit = $commit } |
    ConvertTo-Json | Set-Content (Join-Path $Out "build-manifest.json") -Encoding utf8
Ok ("Total: {0} files, {1} MB in {2}/" -f $files.Count, [math]::Round(($files | Measure-Object Length -Sum).Sum / 1MB, 1), $OutputDir)

if ($Zip -and $Platform -eq "windows") {
    Step "Creating zip"
    $zipPath = Join-Path $Root "Artillery3D-$commit-win64.zip"
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    Compress-Archive -Path (Join-Path $Out "*") -DestinationPath $zipPath -CompressionLevel Optimal
    Ok $zipPath
}

Write-Host "`nRelease build complete: $ExePath" -ForegroundColor Green
if ($Platform -eq "macos") { Write-Host "Ship $OutputDir/Artillery3D.app." }
else { Write-Host "Ship the whole $OutputDir/ folder (executable + pck + data_* folder)." }
