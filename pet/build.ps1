param([switch]$Official)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf=Join-Path $fx 'WPF'
$dest=Join-Path $PWD 'dist\LemonPet'
New-Item -ItemType Directory -Force $dest | Out-Null
Add-Type -AssemblyName System.Drawing
$icon=Join-Path $dest 'LemonPet.ico'
$bitmap=[System.Drawing.Bitmap]::new((Resolve-Path pet/art/11.png).Path)
$small=[System.Drawing.Bitmap]::new($bitmap,128,128)
$handle=$small.GetHicon()
$stream=[IO.File]::Create($icon)
try{[Drawing.Icon]::FromHandle($handle).Save($stream)}finally{$stream.Dispose();$small.Dispose();$bitmap.Dispose()}
$refs=@('System','System.Core','System.Xaml','System.Web.Extensions','System.Drawing','System.Security','System.Windows.Forms') | ForEach-Object {"/r:$fx\$_.dll"}
$refs+=@('PresentationCore','PresentationFramework','WindowsBase')|ForEach-Object {"/r:$wpf\$_.dll"}
$art=Get-ChildItem pet/art/*.png | ForEach-Object {"/resource:$($_.FullName),pet.$($_.Name)"}
$files=Get-ChildItem pet/*.cs |ForEach-Object {$_.FullName}
$refs+=if($Official){'/define:OFFICIAL'}else{'/define:LOCAL_BUILD'}
& "$fx\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 "/win32icon:$icon" "/out:$dest\LemonPet.exe" @refs @art @files
if($LASTEXITCODE){throw 'LemonPet build failed'}
Remove-Item -LiteralPath $icon
Copy-Item pet/README.md "$dest\README.md" -Force
$package=@("$dest\LemonPet.exe","$dest\README.md")
if(Test-Path 'pet/LICENSE'){
 Copy-Item pet/LICENSE "$dest\LICENSE.txt" -Force
 $package+="$dest\LICENSE.txt"
}
Compress-Archive -Path $package -DestinationPath 'dist\LemonPet-Windows.zip' -Force
$hash=(Get-FileHash -Algorithm SHA256 'dist\LemonPet-Windows.zip').Hash.ToLowerInvariant()
Set-Content 'dist\LemonPet-Windows.zip.sha256' "$hash  LemonPet-Windows.zip" -Encoding ascii
Write-Host $hash
