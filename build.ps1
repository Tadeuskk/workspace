# Compila Workspace y deja en la carpeta dist:
#   - Workspace-x.y.exe        → versión portable (un solo archivo, se abre sin instalar)
#   - Workspace-Setup-x.y.exe  → instalador (solo si Inno Setup 6 está instalado)
# Quien descarga la app NO necesita instalar nada: usa .NET Framework 4.8, que ya viene con Windows 10 y 11.
# Para compilar (solo quien desarrolla):
#   winget install Microsoft.DotNet.SDK.10      (obligatorio)
#   winget install JRSoftware.InnoSetup         (opcional, para el instalador)
# Uso: powershell -ExecutionPolicy Bypass -File .\build.ps1

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'src\WorkspaceLauncher\WorkspaceLauncher.csproj'

[xml]$xml = Get-Content $proj
$version = @($xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
if (-not $version) { throw 'No se encontró <Version> en el .csproj.' }
# Versión corta para mostrar: 2.1.0 → "2.1", 2.1.3 → "2.1.3"
$parts = $version.Split('.')
$short = if ($parts.Count -ge 3 -and $parts[2] -ne '0') { "$($parts[0]).$($parts[1]).$($parts[2])" } else { "$($parts[0]).$($parts[1])" }
Write-Host "Compilando Workspace $short..." -ForegroundColor Cyan

$out = Join-Path $root 'publish'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish $proj -c Release -o $out
if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación.' }

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$portable = Join-Path $dist "Workspace-$short.exe"
Copy-Item (Join-Path $out 'Workspace.exe') $portable -Force
Write-Host ("Portable: dist\Workspace-$short.exe ({0:N1} MB)" -f ((Get-Item $portable).Length / 1MB)) -ForegroundColor Green

$iscc = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
if (-not $iscc) {
  $candidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
  )
  $iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $iscc) {
  Write-Host 'Inno Setup 6 no está instalado: se omite el instalador (la versión portable ya está lista).' -ForegroundColor Yellow
  Write-Host 'Para generarlo: winget install JRSoftware.InnoSetup' -ForegroundColor Yellow
  return
}

& $iscc "/DAppVersion=$short" (Join-Path $root 'installer\WorkspaceLauncher.iss')
if ($LASTEXITCODE -ne 0) { throw 'Falló la creación del instalador.' }
$setup = Join-Path $dist "Workspace-Setup-$short.exe"
Write-Host ("Instalador: dist\Workspace-Setup-$short.exe ({0:N1} MB)" -f ((Get-Item $setup).Length / 1MB)) -ForegroundColor Green
