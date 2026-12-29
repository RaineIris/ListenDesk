param([ValidateSet("CacheQA","DragRegionQA","TimelineQA","RecoveryQA")][string]$Suite="DragRegionQA",[string]$OutDir="qa-build")
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$wm="$env:windir\System32\WinMetadata"
$gac="$env:windir\Microsoft.NET\assembly\GAC_MSIL"
function GacAssembly([string]$name){ (Get-ChildItem "$gac\$name" -Recurse -Filter "$name.dll"|Select-Object -First 1).FullName }
$refs=@('System.dll','System.Core.dll','System.Drawing.dll','System.Xml.dll','System.Xml.Linq.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.Net.Http.dll','System.Security.dll','System.Web.Extensions.dll','System.Xaml.dll')|ForEach-Object{"/r:$_"}
$refs+=@("/r:$(GacAssembly 'System.Runtime')","/r:$fx\WPF\PresentationCore.dll","/r:$(GacAssembly 'PresentationFramework')","/r:$(GacAssembly 'WindowsBase')","/r:$(GacAssembly 'UIAutomationTypes')","/r:$(GacAssembly 'UIAutomationProvider')")
foreach($n in 'Windows.Foundation','Windows.Media','Windows.Graphics','Windows.Globalization','Windows.Storage'){$refs+="/r:$wm\$n.winmd"}
$files=@('ReaderCore.cs','EdgeSpeech.cs','DocumentReader.cs','SpeechText.cs','VoiceCatalog.cs','PcmPlayer.cs','UiTheme.cs','SettingsWindows.cs','ModernWindow.cs','TimedTranscript.cs','TimedReadingView.cs','AutoUpdate.cs')
$dest=Join-Path $PSScriptRoot $OutDir
New-Item -ItemType Directory -Force -Path $dest|Out-Null
& "$fx\csc.exe" /nologo /optimize+ /target:exe /platform:x64 /utf8output "/main:ListenDesk.$Suite" "/out:$dest\$Suite.exe" @refs @files "$Suite.cs"
if($LASTEXITCODE -ne 0){throw 'QA compile failed'}
