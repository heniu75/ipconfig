#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Publish the ipconfig CLI as AOT-compiled, trimmed, single-file self-contained
  binaries and install the host-matching binary into the user's bin folder.

.EXAMPLE
  ./publish.ps1
  ./publish.ps1 osx-arm64
  ./publish.ps1 win-x64 linux-x64
#>

[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Rids
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

$allRids = @('osx-arm64', 'osx-x64', 'linux-x64', 'win-x64')
if (-not $Rids -or $Rids.Count -eq 0) { $Rids = $allRids }

$installDir = Join-Path $HOME 'bin'
$artifacts = Join-Path $PSScriptRoot 'artifacts'

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
New-Item -ItemType Directory -Force -Path $artifacts | Out-Null

$built = @()
$failed = @()

foreach ($rid in $Rids) {
    Write-Host "==> publishing $rid"
    $out = Join-Path $artifacts $rid
    if (Test-Path $out) { Remove-Item -Recurse -Force $out }

    & dotnet publish -c Release -r $rid -o $out --nologo -v minimal
    if ($LASTEXITCODE -eq 0) {
        $built += $rid
    } else {
        Write-Warning "publish failed for $rid (cross-compile AOT may need extra toolchain)"
        $failed += $rid
    }
}

# Determine host RID
$localRid = $null
$binName = 'ipconfig'
if ($IsWindows) {
    $localRid = 'win-x64'
    $binName = 'ipconfig.exe'
} elseif ($IsMacOS) {
    $arch = (uname -m).Trim()
    $localRid = if ($arch -eq 'arm64') { 'osx-arm64' } else { 'osx-x64' }
} elseif ($IsLinux) {
    $arch = (uname -m).Trim()
    $localRid = if ($arch -eq 'aarch64') { 'linux-arm64' } else { 'linux-x64' }
}

Write-Host ""
Write-Host "Built:    $($built -join ', ')"
if ($failed.Count -gt 0) { Write-Host "Failed:   $($failed -join ', ')" }

if (-not $localRid) {
    Write-Host "Skipping local install: unrecognized host platform"
    return
}

$src = Join-Path (Join-Path $artifacts $localRid) $binName
if (-not (Test-Path $src)) {
    Write-Host "Skipping local install: $src not found (host RID $localRid was not built)."
    return
}

$dest = Join-Path $installDir $binName
Copy-Item -Force $src $dest

if (-not $IsWindows) { & chmod +x $dest }

Write-Host "==> installed $dest"

$pathSep = [IO.Path]::PathSeparator
$paths = $env:PATH -split [regex]::Escape($pathSep)
if ($paths -notcontains $installDir) {
    Write-Host ""
    Write-Warning "$installDir is not in your PATH."
    if ($IsWindows) {
        Write-Host "Add it via: setx PATH `"%PATH%;$installDir`""
    } else {
        Write-Host "Add this line to your shell rc:"
        Write-Host "    export PATH=`"`$HOME/bin:`$PATH`""
    }
}
