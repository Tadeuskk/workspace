# Compila Workspace Launcher y genera el instalador en la carpeta dist.
# Requisitos: .NET 10 SDK e Inno Setup 6.
#   winget install Microsoft.DotNet.SDK.10
#   winget install JRSoftware.InnoSetup
# Uso: powershell -ExecutionPolicy Bypass -File .\build.ps1

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'src\WorkspaceLauncher\WorkspaceLauncher.csproj'

[xml]$xml = Get-Content $proj
$version = @($xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
if (-not $version) { throw 'No se encontró <Version> en el .csproj.' }
Write-Host "Compilando Workspace Launcher $version..." -ForegroundColor Cyan

$out = Join-Path $root 'publish'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }

dotnet publish $proj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o $out
if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación.' }

$iscc = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
if (-not $iscc) {
  $candidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
  )
  $iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $iscc) { throw 'No se encontró Inno Setup 6. Instálalo con: winget install JRSoftware.InnoSetup' }

& $iscc "/DAppVersion=$version" (Join-Path $root 'installer\WorkspaceLauncher.iss')
if ($LASTEXITCODE -ne 0) { throw 'Falló la creación del instalador.' }

Write-Host "Listo: dist\WorkspaceLauncher-Setup-$version.exe" -ForegroundColor Green
