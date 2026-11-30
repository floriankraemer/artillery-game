<#
.SYNOPSIS
  Smoke test of an exported build: plays a whole headless CPU match and fails if it does not finish cleanly.
.EXAMPLE
  .\tools\smoke-export.ps1 -Executable artifacts\Artillery3D.exe
#>
param(
    [Parameter(Mandatory)] [string] $Executable,
    [int] $TimeoutSeconds = 600
)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Executable).Path
# --log-file instead of redirection: the Windows export is a GUI program without a console.
$log = [IO.Path]::GetTempFileName()
try {
    $p = Start-Process -FilePath $exe -ArgumentList '--headless', '--log-file', "`"$log`"", '--', '--autoplay' -PassThru
    $null = $p.Handle   # without this, ExitCode stays empty on Windows
    if (-not $p.WaitForExit($TimeoutSeconds * 1000)) {
        $p.Kill()
        Get-Content $log | Select-Object -Last 40
        throw "SMOKE FAILED: no exit after $TimeoutSeconds s"
    }
    $output = Get-Content $log
    $output | Select-Object -Last 40
    if ($p.ExitCode -ne 0) { throw "SMOKE FAILED: exit code $($p.ExitCode)" }
    if ($output -match 'SCRIPT ERROR|Unhandled exception|Main flow failed') { throw 'SMOKE FAILED: script errors in the log' }
    if (-not ($output -match 'AUTOPLAY DONE')) { throw 'SMOKE FAILED: match did not finish' }
    Write-Host 'SMOKE OK'
} finally {
    Remove-Item $log -ErrorAction SilentlyContinue
}
