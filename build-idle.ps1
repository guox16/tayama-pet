$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:Tayama.exe /resource:design\tayama-v2.png,open /resource:design\blink.png,closed /r:"$fx\WPF\WindowsBase.dll" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\PresentationFramework.dll" /r:System.Xaml.dll Idle.cs
if ($LASTEXITCODE) {throw 'Build failed'}
