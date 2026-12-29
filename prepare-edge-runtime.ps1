param(
 [Parameter(Mandatory=$true)][string]$Python312,
 [Parameter(Mandatory=$true)][string]$PythonEmbedZip,
 [string]$AppDirectory="dist"
)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$python = (Get-Command $Python312 -ErrorAction Stop).Source
& $python -c "import sys,struct; assert sys.version_info[:2] == (3,12) and struct.calcsize('P') == 8, 'Python 3.12 x64 required'"
if($LASTEXITCODE -ne 0){throw 'Python 3.12 x64 is required'}
$app=Join-Path $PSScriptRoot $AppDirectory
$edge=Join-Path $app 'edge'
$runtime=Join-Path $edge 'python'
$deps=Join-Path $edge 'deps'
if(Test-Path $runtime){throw 'Choose a clean AppDirectory; a runtime already exists'}
New-Item -ItemType Directory -Force $runtime,$deps | Out-Null
Expand-Archive -LiteralPath $PythonEmbedZip -DestinationPath $runtime
if(-not (Test-Path (Join-Path $runtime 'python312.zip'))){throw 'Expected an official Python 3.12 x64 embeddable archive'}
@('python312.zip','.','..\deps') | Set-Content -Encoding ASCII (Join-Path $runtime 'python312._pth')
& $python -m pip install --disable-pip-version-check --no-cache-dir --only-binary=:all: --target $deps -r (Join-Path $PSScriptRoot 'edge-requirements.lock')
if($LASTEXITCODE -ne 0){throw 'Installing TTS dependencies failed'}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'edge_bridge.py'),(Join-Path $PSScriptRoot 'voice-catalog.json') -Destination $edge
