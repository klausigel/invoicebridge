# SPDX-License-Identifier: AGPL-3.0-or-later
#requires -Version 7.6
param([Parameter(Mandatory)][string]$ReferencePdf,
    [string]$AssemblyPath = "$PSScriptRoot\..\desktop\bin\Release\net10.0-windows\InvoiceBridge.Desktop.dll")
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\Use-KigProfile.ps1" -ReferencePdf $ReferencePdf -AssemblyPath $AssemblyPath
$base = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'KIG'
$temp = [IO.Directory]::CreateTempSubdirectory('InvoiceBridge-transfer-')
$testRoot = $temp.FullName
$options = @{Root=$testRoot; ReferencePdf=$ReferencePdf; AssemblyPath=$AssemblyPath}
function Get-Stamp($path) { (Get-FileHash -LiteralPath $path).Hash }
try {
    foreach ($name in 'InvoiceBridge','InvoiceBridge-Dev') {
        $rel = "$name\config"
        $null = [IO.Directory]::CreateDirectory((Join-Path $testRoot $rel))
        [IO.File]::Copy("$base\$rel\appsettings.json","$testRoot\$rel\appsettings.json")
    }
    $dest = "$testRoot\InvoiceBridge\config"
    $source = "$testRoot\InvoiceBridge-Dev\config\appsettings.json"
    $target = "$dest\appsettings.json"
    $prev = Get-Stamp $target
    $initial = Get-Stamp $source
    [IO.File]::WriteAllText("$dest\output.json",'{}')
    $null = Invoke-ProfileTransfer @options
    try { $null = Invoke-ProfileTransfer @options -Activate; throw 'Missing protection' }
    catch { if ($_.Exception.Message -notlike 'Bestehendes Profil geschützt*') { throw } }
    if ((Get-Stamp $target) -ne $prev) { throw 'Preview changed target' }
    $null = Invoke-ProfileTransfer @options -Activate -ArchiveCurrent
    $backups = @(Get-ChildItem -LiteralPath "$testRoot\InvoiceBridge" -Directory -Filter 'config-backup-*')
    if ($backups.Count -ne 1 -or (Get-Stamp "$($backups[0].FullName)\appsettings.json") -ne $prev -or
        !(Test-Path -LiteralPath "$($backups[0].FullName)\output.json") -or (Test-Path -LiteralPath "$dest\output.json") -or
        (Get-Stamp $source) -ne $initial -or (Get-Stamp $target) -ne $initial) { throw 'Transfer mismatch' }
    $null = Invoke-ProfileTransfer @options -Activate
    Write-Output 'PASS dry run, conflict, backup, independent profile copy, no folder carryover, repeat'
} finally {
    if ($temp.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and $temp.Name.StartsWith('InvoiceBridge-transfer-')) {
        $temp.Delete($true)
    }
}
