param([string]$Iscc, [string]$Python)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework\v4.0.30319"
New-Item -ItemType Directory -Force release | Out-Null
$refs=@("/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\WindowsBase.dll",'/r:System.Xaml.dll')
& "$fx\csc.exe" /nologo /out:release\Brand.exe @refs Studio\Brand.cs
if($LASTEXITCODE){throw 'Icon compiler failed'}
& .\release\Brand.exe
if($LASTEXITCODE){throw 'Icon generation failed'}
& "$fx\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /out:release\PocketDeck.exe /win32icon:release\PocketDeck.ico /resource:release\Logo.png,Logo.png /resource:Studio\Theme.xaml,Theme.xaml /resource:Studio\firmware.py,firmware.py /resource:Studio\default.json,default.json @refs /r:System.Web.Extensions.dll Studio\Studio.cs
if($LASTEXITCODE){throw 'Compile failed'}
$p=Start-Process .\release\PocketDeck.exe -ArgumentList '--test' -WorkingDirectory $PWD.Path -Wait -PassThru -WindowStyle Hidden
Get-Content release\result.txt
if($p.ExitCode){throw 'Editor test failed'}
if($Python){
    & $Python -B Studio\test_firmware.py
    if($LASTEXITCODE){throw 'Firmware simulation failed'}
}
Copy-Item deck.py release\original-deck.py
Compress-Archive -LiteralPath release\PocketDeck.exe,README.md,release\original-deck.py -DestinationPath release\PocketDeck-Studio-Windows.zip -Force
if($Iscc){
    & $Iscc /Qp Studio\Setup.iss
    if($LASTEXITCODE){throw 'Installer build failed'}
}
