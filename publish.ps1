# Builds the app into .\publish
#   TimeMachine.exe   the window, and (with --agent) the background saver
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
if (Test-Path publish) { Remove-Item publish -Recurse -Force }
dotnet publish src/TimeMachine.App -c Release -o publish
Remove-Item publish\*.pdb -ErrorAction SilentlyContinue
Get-ChildItem publish | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
