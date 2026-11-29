# Compila o Anti Duplo Clique com o compilador C# que já vem no Windows e instala para o usuário atual.
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$destino = "$env:LOCALAPPDATA\Programs\AntiDuploClique"
$exe = "$destino\AntiDuploClique.exe"
$build = "$src\bin"
New-Item -ItemType Directory -Force $build, $destino | Out-Null

# Ícone do programa (contorno de mouse verde) gerado na hora.
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 64, 64
$g = [System.Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'
$verde = [System.Drawing.Color]::FromArgb(52, 211, 153)
$caneta = New-Object System.Drawing.Pen $verde, 6
$g.DrawArc($caneta, 14, 4, 36, 36, 180, 180); $g.DrawArc($caneta, 14, 24, 36, 36, 0, 180)
$g.DrawLine($caneta, 14, 22, 14, 42); $g.DrawLine($caneta, 50, 22, 50, 42); $g.DrawLine($caneta, 32, 6, 32, 24)
$g.FillEllipse((New-Object System.Drawing.SolidBrush $verde), 37, 11, 10, 10)
$ico = [System.Drawing.Icon]::FromHandle($bmp.GetHicon())
$fs = [IO.File]::Create("$build\icone.ico"); $ico.Save($fs); $fs.Close()

& "$fw\csc.exe" /nologo /target:winexe /optimize+ /out:"$build\AntiDuploClique.exe" /win32icon:"$build\icone.ico" `
    /r:"$wpf\PresentationFramework.dll" /r:"$wpf\PresentationCore.dll" /r:"$wpf\WindowsBase.dll" /r:"$fw\System.Xaml.dll" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll `
    "$src\App.cs" "$src\Filtro.cs"
if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar" }

$p = Start-Process "$build\AntiDuploClique.exe" -ArgumentList '--teste' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Autoteste falhou" }

Get-Process AntiDuploClique -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Copy-Item "$build\AntiDuploClique.exe" $exe -Force

$shell = New-Object -ComObject WScript.Shell
foreach ($lnk in "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Anti Duplo Clique.lnk", "$([Environment]::GetFolderPath('Desktop'))\Anti Duplo Clique.lnk") {
    $atalho = $shell.CreateShortcut($lnk)
    $atalho.TargetPath = $exe; $atalho.IconLocation = "$exe,0"; $atalho.Description = 'Bloqueia cliques duplos falsos do mouse'; $atalho.Save()
}
Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name AntiDuploClique -Value "`"$exe`" --bandeja"
# Windows 11 só abre na inicialização o que estiver aprovado aqui (o botão em Configurações > Aplicativos > Inicialização).
New-Item -Force 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' | Out-Null
Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' -Name AntiDuploClique -Type Binary -Value ([byte[]](2,0,0,0,0,0,0,0,0,0,0,0))

Start-Process $exe
"Instalado em $destino"
