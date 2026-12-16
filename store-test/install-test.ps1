# Installs Time Machine on THIS PC as a signed test package, so it behaves like the Store build:
# it starts with Windows and File Explorer shows "Browse history" on right-click.
# Run from an ADMIN PowerShell (only to trust the test certificate):   pwsh store-test\install-test.ps1
#
# It creates a self-signed certificate "CN=TimeMachine Test" (once), trusts it on this PC only
# (LocalMachine\TrustedPeople), signs the package with it and installs it. Nothing is uploaded anywhere.
# Remove everything later with:   pwsh store-test\install-test.ps1 -Uninstall
param([string]$SdkBin = '', [switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$repo = Split-Path $here -Parent
$subject = 'CN=TimeMachine Test'

if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this from PowerShell opened with "Run as administrator" (it trusts the test certificate on this PC).'
}

# Any earlier install: the test package, and leftovers of the old shadow-copy version (its service and skip list).
Get-AppxPackage -Name 'StyrO.TimeMachine' -AllUsers -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue
if (Get-Service TimeMachine -ErrorAction SilentlyContinue) {
    sc.exe stop TimeMachine | Out-Null
    Start-Sleep -Seconds 2
    sc.exe delete TimeMachine | Out-Null
    Start-Sleep -Seconds 1
}
Remove-ItemProperty -Path 'HKLM:\SYSTEM\CurrentControlSet\Control\BackupRestore\FilesNotToSnapshot' -Name 'TimeMachine' -ErrorAction SilentlyContinue
if ($Uninstall) {
    Get-ChildItem Cert:\LocalMachine\TrustedPeople, Cert:\CurrentUser\My | Where-Object Subject -eq $subject | Remove-Item
    'Removed the test package, the dev service and the test certificate.'
    return
}

# Windows SDK tools.
if (-not $SdkBin) {
    $tool = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin\10.*\x64\signtool.exe' -ErrorAction SilentlyContinue |
        Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
    if (-not $tool) { throw 'Windows SDK not found (signtool.exe). Install it, or pass -SdkBin.' }
    $SdkBin = $tool.DirectoryName
}

# 1) Build the package with the test publisher.
$out = Join-Path $here 'out'
& (Join-Path $repo 'store-submit\build-store-package.ps1') -SdkBin $SdkBin -Publisher $subject -OutDir $out
$msix = Get-ChildItem (Join-Path $out '*.msix') | Select-Object -First 1

# 2) Test certificate: make once, trust on this PC.
$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object Subject -eq $subject | Select-Object -First 1
if (-not $cert) {
    $cert = New-SelfSignedCertificate -Type Custom -Subject $subject -KeyUsage DigitalSignature -FriendlyName 'Time Machine test signing' `
        -CertStoreLocation Cert:\CurrentUser\My -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
}
$cer = Join-Path $env:TEMP 'timemachine-test.cer'
Export-Certificate -Cert $cert -FilePath $cer | Out-Null
Import-Certificate -FilePath $cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
Remove-Item $cer

# 3) Sign and install.
& (Join-Path $SdkBin 'signtool.exe') sign /fd SHA256 /sha1 $cert.Thumbprint $msix.FullName
if ($LASTEXITCODE) { throw 'signtool failed' }
Add-AppxPackage -Path $msix.FullName
'Installed. Start "Time Machine" from the Start menu, or right-click a folder in File Explorer and choose "Browse history".'
'If the menu entry is missing, restart Explorer:  Stop-Process -Name explorer'
