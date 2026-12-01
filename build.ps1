# Compila Workspace y deja en la carpeta dist:
#   - Workspace-x.y.exe        → versión portable (un solo archivo, se abre sin instalar)
#   - Workspace-Setup-x.y.exe  → instalador (solo si Inno Setup 6 está instalado)
#   - SHA256SUMS.txt           → huella de cada archivo, para comprobar que nadie los modificó
# Quien descarga la app NO necesita instalar nada: usa .NET Framework 4.8, que ya viene con Windows 10 y 11.
# Para compilar (solo quien desarrolla):
#   winget install Microsoft.DotNet.SDK.10      (obligatorio)
#   winget install JRSoftware.InnoSetup         (opcional, para el instalador)
# Uso: powershell -ExecutionPolicy Bypass -File .\build.ps1   (agrega -SkipTests para no correr las pruebas)

param([switch]$SkipTests)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'src\Workspace\Workspace.csproj'
$tests = Join-Path $root 'tests\Workspace.Tests\Workspace.Tests.csproj'

[xml]$xml = Get-Content $proj
$version = @($xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
if (-not $version) { throw 'No se encontró <Version> en el .csproj.' }
# Versión corta para mostrar: 2.1.0 → "2.1", 2.1.3 → "2.1.3"
$parts = $version.Split('.')
$short = if ($parts.Count -ge 3 -and $parts[2] -ne '0') { "$($parts[0]).$($parts[1]).$($parts[2])" } else { "$($parts[0]).$($parts[1])" }

# En GitHub, al compilar una etiqueta (v2.2), la etiqueta tiene que coincidir con la versión del .csproj.
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -ne "v$short") {
  throw "La etiqueta $($env:GITHUB_REF_NAME) no coincide con la versión del .csproj ($version → v$short)."
}
Write-Host "Compilando Workspace $short..." -ForegroundColor Cyan

if (-not $SkipTests) {
  Write-Host 'Corriendo las pruebas...' -ForegroundColor Cyan
  dotnet test $tests -c Release --nologo
  if ($LASTEXITCODE -ne 0) { throw 'Fallaron las pruebas: no se genera nada.' }
}

$out = Join-Path $root 'publish'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish $proj -c Release -o $out --nologo
if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación.' }

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$portable = Join-Path $dist "Workspace-$short.exe"
Copy-Item (Join-Path $out 'Workspace.exe') $portable -Force
Write-Host ("Portable: dist\Workspace-$short.exe ({0:N1} MB)" -f ((Get-Item $portable).Length / 1MB)) -ForegroundColor Green
$files = @($portable)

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
}
else {
  & $iscc /Q "/DAppVersion=$short" (Join-Path $root 'installer\Workspace.iss')
  if ($LASTEXITCODE -ne 0) { throw 'Falló la creación del instalador.' }
  $setup = Join-Path $dist "Workspace-Setup-$short.exe"
  Write-Host ("Instalador: dist\Workspace-Setup-$short.exe ({0:N1} MB)" -f ((Get-Item $setup).Length / 1MB)) -ForegroundColor Green
  $files += $setup
}

# Huellas SHA-256: se publican junto a los archivos para que cualquiera pueda comprobar que la descarga no fue modificada.
$sums = $files | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path $_ -Leaf) }
# Con saltos de línea de Linux: así también funciona "sha256sum -c SHA256SUMS.txt" (Linux, macOS, Git Bash).
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"), (New-Object Text.ASCIIEncoding))
Write-Host 'Huellas: dist\SHA256SUMS.txt' -ForegroundColor Green
