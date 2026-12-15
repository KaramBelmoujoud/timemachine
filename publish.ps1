# Builds both executables into .\publish
#   TimeMachine.exe          the timeline browser (WPF), started on demand
#   TimeMachine.Service.exe  the snapshot service (runs as LocalSystem)
# For a dev install of the service without the MSIX (elevated PowerShell):
#   sc.exe create TimeMachine binPath= "$PWD\publish\TimeMachine.Service.exe" start= auto; sc.exe start TimeMachine
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
if (Test-Path publish) { Remove-Item publish -Recurse -Force }
dotnet publish src/TimeMachine.App -c Release -o publish
dotnet publish src/TimeMachine.Service -c Release -o publish
Remove-Item publish\*.pdb -ErrorAction SilentlyContinue
Get-ChildItem publish | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
