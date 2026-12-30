param([switch]$Test,[switch]$DraftAppQA,[switch]$NativeQA,[string]$OutDir="dist",[switch]$OfficialRelease)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$wm="$env:windir\System32\WinMetadata"
$gac="$env:windir\Microsoft.NET\assembly\GAC_MSIL"
function GacAssembly([string]$name){ (Get-ChildItem "$gac\$name" -Recurse -Filter "$name.dll"|Select-Object -First 1).FullName }
$refs=@('System.dll','System.Core.dll','System.Drawing.dll','System.Xml.dll','System.Xml.Linq.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.Net.Http.dll','System.Security.dll','System.Web.Extensions.dll','System.Xaml.dll')|ForEach-Object{"/r:$_"}
$refs+=@("/r:$(GacAssembly 'System.Runtime')","/r:$fx\WPF\PresentationCore.dll","/r:$(GacAssembly 'PresentationFramework')","/r:$(GacAssembly 'WindowsBase')","/r:$(GacAssembly 'UIAutomationTypes')","/r:$(GacAssembly 'UIAutomationProvider')")
foreach($n in 'Windows.Foundation','Windows.Media','Windows.Graphics','Windows.Globalization','Windows.Storage'){$refs+="/r:$wm\$n.winmd"}
$files=@('ReaderCore.cs','EdgeSpeech.cs','DocumentReader.cs','SpeechText.cs','VoiceCatalog.cs','PcmPlayer.cs','UiTheme.cs','SettingsWindows.cs','ModernWindow.cs','ReadingLibrary.cs','LibraryWindow.cs','FeedbackWindow.cs','UpdateToastWindow.cs','TimedTranscript.cs','TimedReadingView.cs','AutoUpdate.cs')
$dest=Join-Path $PSScriptRoot $OutDir
New-Item -ItemType Directory -Force -Path $dest|Out-Null
if(Test-Path -LiteralPath "previews"){New-Item -ItemType Directory -Force -Path (Join-Path $dest "previews")|Out-Null;Get-ChildItem -LiteralPath "previews" -File -Filter "*.wav"|ForEach-Object{Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $dest "previews") -Force}}
$defines=@(); if($OfficialRelease){$defines+='/define:LISTENDESK_OFFICIAL'}
& "$fx\csc.exe" @defines /nologo /optimize+ /target:winexe /platform:x64 /utf8output /main:ListenDesk.DesktopProgram "/win32manifest:app.manifest" "/win32icon:app.ico" "/out:$dest\ListenDesk.exe" @refs @files
if($LASTEXITCODE -ne 0){throw 'Compile failed'}

