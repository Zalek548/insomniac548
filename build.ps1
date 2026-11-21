# Compila o Insomniac548 (icone + executavel). Requer .NET Framework (ja vem no Windows).
$ErrorActionPreference = "Stop"
$dir = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" }

Write-Host "1/3  Compilando gerador de icone..."
& $csc /nologo /target:exe /out:"$dir\MakeIcon.exe" /reference:System.Drawing.dll "$dir\MakeIcon.cs" "$dir\WinIcons.cs"
if ($LASTEXITCODE -ne 0) { throw "falha compilando MakeIcon" }

Write-Host "2/3  Gerando insomniac.ico..."
Start-Process -FilePath "$dir\MakeIcon.exe" -WorkingDirectory $dir -Wait -NoNewWindow

Write-Host "3/3  Compilando Insomniac548.exe..."
& $csc /nologo /unsafe /target:winexe /win32icon:"$dir\insomniac.ico" /out:"$dir\Insomniac548.exe" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "$dir\GdiPrank.cs" "$dir\WinIcons.cs"
if ($LASTEXITCODE -ne 0) { throw "falha compilando Insomniac548" }

Write-Host "OK -> $dir\Insomniac548.exe"
