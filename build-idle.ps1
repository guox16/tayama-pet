param([string]$OutputPath = 'Tayama.exe')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:"$OutputPath" /resource:design\blink.png,closed /resource:design\jump-tayama.png,jump0 /resource:design\jump-yamada.png,jump1 /resource:design\step-tayama.png,step0 /resource:design\step-yamada.png,step1 /resource:design\settle-tayama.png,settle0 /resource:design\settle-yamada.png,settle1 /r:"$fx\WPF\WindowsBase.dll" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\PresentationFramework.dll" /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /resource:Theme.xaml,theme SmartSelection.cs Idle.cs Smoking.cs SmokePreview.cs Whirl.cs Screenshot.cs TextTool.cs Theme.cs
if ($LASTEXITCODE) {throw 'Build failed'}
