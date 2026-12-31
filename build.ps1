$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework\v4.0.30319"
New-Item -ItemType Directory -Force release | Out-Null
& "$fx\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /out:release\PocketDeck.exe /resource:Studio\firmware.py,firmware.py /resource:Studio\default.json,default.json /r:"$fx\WPF\PresentationFramework.dll" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Web.Extensions.dll Studio\Studio.cs
if($LASTEXITCODE){throw 'Compile failed'}
$p=Start-Process .\release\PocketDeck.exe -ArgumentList '--test' -WorkingDirectory $PWD.Path -Wait -PassThru -WindowStyle Hidden
Get-Content release\result.txt
if($p.ExitCode){throw 'Editor test failed'}
