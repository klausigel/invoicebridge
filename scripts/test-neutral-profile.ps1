# SPDX-License-Identifier: AGPL-3.0-or-later
# Run with PowerShell 7.6+ against the neutral Release build.
param([string]$AssemblyPath = "$PSScriptRoot\..\desktop\bin\Release\net10.0-windows\InvoiceBridge.Desktop.dll")
$ErrorActionPreference = 'Stop'
$dll = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
if ($dll.GetManifestResourceNames() -contains 'InvoiceBridge.Profile' -or $dll.GetType('HassfaPackage')) {
    throw 'Customer profile in neutral assembly'
}
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$load = $dll.GetType('LocalProfile').GetMethod('Load', $flags)
$key = $dll.GetType('DesktopEdition').GetField('CompanyKey', $flags).GetRawConstantValue()
if ($key -cne 'Company') { throw 'Unexpected company key' }
$dir = [IO.Directory]::CreateTempSubdirectory('InvoiceBridge-schema-')
$file = Join-Path $dir.FullName 'settings.json'
try {
    foreach ($section in 'Company','Hassfa') {
        $json = '{"' + $section + '":{"Name":"Example"}}'
        [IO.File]::WriteAllText($file, $json)
        if ($load.Invoke($null, @([string]$file)).Name -cne 'Example' -or [IO.File]::ReadAllText($file) -cne $json) {
            throw 'Unexpected profile or implicit migration'
        }
    }
    foreach ($bad in '{}','{"Company":{},"Hassfa":{}}','{"Company":{},"Company":{}}','{"Hassfa":{},"Hassfa":{}}') {
        [IO.File]::WriteAllText($file, $bad)
        try {
            $null = $load.Invoke($null, @([string]$file))
            throw 'Ambiguous or missing profile accepted'
        } catch {
            if ($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]) { throw }
        }
        if ([IO.File]::ReadAllText($file) -cne $bad) { throw 'Unexpected write' }
    }
    Write-Output 'PASS neutral resources, current and legacy keys, ambiguous and missing records, no writes'
} finally {
    [IO.File]::Delete($file)
    $dir.Delete()
}
