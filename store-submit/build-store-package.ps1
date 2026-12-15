# Builds the UNSIGNED Microsoft Store package for upload to Partner Center:  store-submit\out\<Identity>_<Version>_x64.msix
# The Store signs it itself. Nothing here signs anything, installs anything, or touches any certificate store.
# Needs the .NET SDK and the Windows SDK (makeappx.exe, makepri.exe).
#   pwsh store-submit\build-store-package.ps1 [-SdkBin "C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64"]
#   -Publisher / -OutDir are for the local test install (store-test\install-test.ps1); leave them out for the Store build.
param(
    [string]$SdkBin = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64',
    [string]$Publisher = 'CN=B9FF9EB5-D364-4704-B87C-B82CB3540B0E',
    [string]$OutDir = ''
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$repo = Split-Path $here -Parent
$makeappx = Join-Path $SdkBin 'makeappx.exe'; $makepri = Join-Path $SdkBin 'makepri.exe'
foreach ($t in $makeappx, $makepri) { if (-not (Test-Path $t)) { throw "Not found: $t (install the Windows SDK, or pass -SdkBin)" } }

# 1) Release build of both exes into a staging folder.
$staging = Join-Path $here 'staging'
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
dotnet publish (Join-Path $repo 'src\TimeMachine.App') -c Release -o $staging | Out-Null
if ($LASTEXITCODE) { throw 'publish (app) failed' }
dotnet publish (Join-Path $repo 'src\TimeMachine.Service') -c Release -o $staging | Out-Null
if ($LASTEXITCODE) { throw 'publish (service) failed' }
Remove-Item (Join-Path $staging '*.pdb') -ErrorAction SilentlyContinue

# 2) Package layout: the two exes, the manifest and the logos.
$layout = Join-Path $here 'layout'; $out = if ($OutDir) { $OutDir } else { Join-Path $here 'out' }
Remove-Item $layout, $out -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $layout, $out | Out-Null
Copy-Item (Join-Path $staging 'TimeMachine.exe'), (Join-Path $staging 'TimeMachine.Service.exe') $layout
Copy-Item (Join-Path $here 'AppxManifest.xml') $layout
$manifestPath = Join-Path $layout 'AppxManifest.xml'
(Get-Content $manifestPath -Raw) -replace 'Publisher="CN=[^"]*"', ('Publisher="' + $Publisher + '"') | Set-Content $manifestPath -Encoding utf8
Copy-Item (Join-Path $here 'Assets') (Join-Path $layout 'Assets') -Recurse

# 3) resources.pri, so Windows picks the right scale/target-size logo.
$cfg = Join-Path $here 'priconfig.xml'
& $makepri createconfig /cf $cfg /dq en-US /pv 10.0.0 /o | Out-Null
if ($LASTEXITCODE) { throw 'makepri createconfig failed' }
# A single .msix needs ONE resources.pri; the default config also asks for split resource packs, which are for bundles.
(Get-Content $cfg -Raw) -replace '(?s)<packaging>.*?</packaging>', '' | Set-Content $cfg -Encoding utf8
& $makepri new /pr $layout /cf $cfg /mn (Join-Path $layout 'AppxManifest.xml') /of (Join-Path $layout 'resources.pri') /o | Out-Null
if ($LASTEXITCODE) { throw 'makepri new failed' }
Remove-Item $cfg -ErrorAction SilentlyContinue

# 4) Pack (makeappx validates the manifest and every referenced file), unsigned.
[xml]$m = Get-Content (Join-Path $layout 'AppxManifest.xml')
$id = $m.Package.Identity
$msix = Join-Path $out ("{0}_{1}_{2}.msix" -f $id.Name, $id.Version, $id.ProcessorArchitecture)
& $makeappx pack /d $layout /p $msix /o
if ($LASTEXITCODE) { throw 'makeappx pack failed' }

# 5) Re-open the result and check what the Store will look at.
$check = Join-Path $env:TEMP ('tm-store-check-' + [guid]::NewGuid().ToString('N'))
& $makeappx unpack /p $msix /d $check /o | Out-Null
if ($LASTEXITCODE) { throw 'makeappx unpack failed' }
[xml]$u = Get-Content (Join-Path $check 'AppxManifest.xml')
$problems = @()
if ($u.Package.Identity.Publisher -ne $Publisher) { $problems += 'Publisher' }
if ($u.Package.Properties.PublisherDisplayName -ne 'StyrO') { $problems += 'PublisherDisplayName' }
if ($u.Package.Identity.Version -notmatch '^\d+\.\d+\.\d+\.0$') { $problems += 'Version must end in .0' }
foreach ($f in 'TimeMachine.exe', 'TimeMachine.Service.exe', 'resources.pri') { if (-not (Test-Path (Join-Path $check $f))) { $problems += "missing $f" } }
Remove-Item $check -Recurse -Force
if ($problems) { throw ('Package check failed: ' + ($problems -join ', ')) }
$sig = (Get-AuthenticodeSignature $msix).Status
"Built: $msix"
("  {0:N1} MB, signature: {1} (expected: NotSigned - the Store signs it)" -f ((Get-Item $msix).Length / 1MB), $sig)
