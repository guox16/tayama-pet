param([string]$OutputPath = 'Tayama.exe')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$meta = "$env:windir\System32\WinMetadata"
$ocr = @('AI','Media','Foundation','Graphics','Globalization','Storage') | ForEach-Object { "/r:$meta\Windows.$_.winmd" }
$model = 'models\ch_PP-OCRv4_rec_infer.onnx'
$ocr += "/resource:$model,recognizer", "/resource:models\LICENSE-2.0.txt,recognizer-license", "/resource:models\README.md,recognizer-notice"
& "$fx\csc.exe" @ocr /r:"$fx\System.Runtime.WindowsRuntime.dll" /r:"$fx\System.Runtime.dll" /r:"$fx\System.Runtime.InteropServices.WindowsRuntime.dll" /r:System.Net.Http.dll /r:System.Security.dll /r:System.Web.Extensions.dll /nologo /target:winexe /win32icon:design\tayama.ico /resource:design\tayama.ico,tayama.ico /optimize+ /codepage:65001 /out:"$OutputPath" /resource:design\blink.png,closed /resource:design\jump-tayama.png,jump0 /resource:design\jump-yamada.png,jump1 /resource:design\step-tayama.png,step0 /resource:design\step-yamada.png,step1 /resource:design\settle-tayama.png,settle0 /resource:design\settle-yamada.png,settle1 /r:"$fx\WPF\WindowsBase.dll" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\PresentationFramework.dll" /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /resource:Theme.xaml,theme SmartSelection.cs Idle.cs Smoking.cs SmokePreview.cs Whirl.cs Screenshot.cs Settings.cs ScreenshotText.cs LineRecognizer.cs TextTool.cs Theme.cs
if ($LASTEXITCODE) {throw 'Build failed'}
