# SPDX-License-Identifier: AGPL-3.0-or-later
#requires -Version 7.6
# One-time, local operator tool. No profile data is copied into a build.
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$ReferencePdf,
    [string]$AssemblyPath = "$PSScriptRoot\..\desktop\bin\Release\net10.0-windows\InvoiceBridge.Desktop.dll",
    [switch]$Activate,
    [switch]$ArchiveCurrent
)
$ErrorActionPreference = 'Stop'
function Invoke-ProfileTransfer {
    [CmdletBinding(SupportsShouldProcess)]
    param([string]$Root, [string]$ReferencePdf, [string]$AssemblyPath, [switch]$Activate, [switch]$ArchiveCurrent)
    if ($ArchiveCurrent -and !$Activate) { throw 'Sicherung nur zusammen mit einer expliziten Aktivierung möglich.' }
    $source = Join-Path $Root 'InvoiceBridge-Dev\config\appsettings.json'
    $homeDir = Join-Path $Root 'InvoiceBridge'
    $dest = Join-Path $homeDir 'config'
    $file = Join-Path $dest 'appsettings.json'
    foreach ($item in $Root,$homeDir,$dest,$file,(Join-Path $Root 'InvoiceBridge-Dev'),(Split-Path $source),$source) {
        if ((Test-Path -LiteralPath $item) -and ((Get-Item -Force -LiteralPath $item).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Profilpfad enthält eine Verknüpfung. Übernahme gesperrt.'
        }
    }
    $assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
    $model = $assembly.GetType('LocalProfile')
    $reader = $assembly.GetType('KigProfile')
    if (!$reader -or $assembly.GetType('DesktopEdition').GetField('CompanyKey',[Reflection.BindingFlags]'Static,NonPublic').GetRawConstantValue() -cne 'Company') {
        throw 'Für die Prüfung wird der neutrale Desktop-Build benötigt.'
    }
    $load = $model.GetMethod('Load',[Reflection.BindingFlags]'Static,NonPublic')
    $create = $model.GetMethod('Create',[Reflection.BindingFlags]'Instance,NonPublic')
    $validate = $model.GetMethod('Validate',[Reflection.BindingFlags]'Instance,NonPublic')
    function Get-VerifiedProfile([string]$Path) {
        $profile = $load.Invoke($null,@($Path))
        if (!$profile) { throw 'Profil fehlt.' }
        $null = $validate.Invoke($profile,@($profile.TaxId))
        return $profile
    }
    function Get-ProfileStamp([string]$Path) {
        if ([IO.File]::Exists($Path)) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
        return ''
    }
    $initial = Get-ProfileStamp $source
    $previous = Get-ProfileStamp $file
    if (!$initial -or !(Get-Content -Raw -LiteralPath $source | ConvertFrom-Json).Company) {
        throw 'Kein neutrales Entwicklungsprofil gefunden.'
    }
    $company = Get-VerifiedProfile $source
    $pdf = (Resolve-Path -LiteralPath $ReferencePdf).Path
    if ((Get-Item -LiteralPath $pdf).Length -gt 1MB) { throw 'Musterrechnung zu groß.' }
    $null = $reader.GetMethod('ReadPdf').Invoke([Activator]::CreateInstance($reader),@($pdf,$company))
    Write-Output 'Entwicklungsprofil, Konten und KIG-Referenzrechnung erfolgreich geprüft.'
    $existing = Test-Path -LiteralPath $dest
    if ($existing) {
        if (!$previous) { throw 'Zielordner ohne lesbares Profil. Bitte separat prüfen.' }
        $old = Get-VerifiedProfile $file
        if ($previous -eq $initial) { Write-Output 'Profil bereits identisch.'; return }
        if ($old.TaxId -ne $company.TaxId) { Write-Output 'Konflikt: Das Ziel gehört zu einem anderen Aussteller.' }
        else { Write-Output 'Das Ziel enthält abweichende Firmendaten.' }
        if (Get-ChildItem -LiteralPath $dest -Force | Where-Object { $_.PSIsContainer -or $_.LinkType -or $_.Name -notin 'appsettings.json','source.json','output.json' }) {
            throw 'Unbekannte Dateien im Ziel. Bitte separat prüfen.'
        }
    }
    if (!$Activate) { Write-Output 'Nur Prüfung. Keine Änderung.'; return }
    if ($existing -and !$ArchiveCurrent) { throw 'Bestehendes Profil geschützt. Sicherung muss ausdrücklich gewählt werden.' }
    if (!( $PSCmdlet.ShouldProcess('Neutrales Benutzerprofil', 'Bisherige Konfiguration separat bewahren und geprüfte KIG-Kopie aktivieren'))) { return }
    $mutex = [Threading.Mutex]::new($false,'Local\Kig.InvoiceBridge.Profile')
    try {
        if (!$mutex.WaitOne(2000)) { throw 'Profil wird gerade bearbeitet.' }
        try {
            $live = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'KIG'
            if ($Root -eq $live -and (Get-Process -Name InvoiceBridge.Desktop -ErrorAction SilentlyContinue)) { throw 'Zuerst alle InvoiceBridge-Fenster schließen.' }
            $null = [IO.Directory]::CreateDirectory($homeDir)
            $id = [guid]::NewGuid().ToString('N')
            $stage = Join-Path $homeDir "config-new-$id"
            $backup = Join-Path $homeDir "config-backup-$id"
            $stagedFile = Join-Path $stage 'appsettings.json'
            $null = $create.Invoke($company,@([string]$stagedFile))
            if ((Get-ProfileStamp $source) -ne $initial -or (Get-ProfileStamp $file) -ne $previous) {
                [IO.File]::Delete($stagedFile)
                [IO.Directory]::Delete($stage)
                throw 'Konfiguration zwischenzeitlich geändert. Abbruch.'
            }
            if ($existing) { [IO.Directory]::Move($dest,$backup) }
            try { [IO.Directory]::Move($stage,$dest) }
            catch {
                if ($existing -and !(Test-Path -LiteralPath $dest)) { [IO.Directory]::Move($backup,$dest) }
                throw
            }
            if ($existing) { Write-Output "Unveränderte bisherige Konfiguration in config-backup-$id." }
            Write-Output 'KIG-Kopie aktiv. Ausgabe- und CSV-Ordner bitte separat festlegen.'
        } finally { $mutex.ReleaseMutex() }
    } finally { $mutex.Dispose() }
}
if ($MyInvocation.InvocationName -ne '.') {
    $root = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'KIG'
    Invoke-ProfileTransfer -Root $root -ReferencePdf $ReferencePdf -AssemblyPath $AssemblyPath -Activate:$Activate -ArchiveCurrent:$ArchiveCurrent
}
