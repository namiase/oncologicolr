#Requires -Version 5.1
<#
.SYNOPSIS
  Arma el paquete para instalar Trabajo Social en la máquina del instituto (se ejecuta en la computadora
  de desarrollo, no en la del instituto).

.DESCRIPTION
      powershell -ExecutionPolicy Bypass -File .\deploy\publicar.ps1
  Deja en deploy\salida\ una carpeta y un .zip "TrabajoSocial-<fecha>-<versión>" con:
    app\           el sistema completo (API + pantallas), autocontenido: la máquina del instituto no
                   necesita instalar .NET;
    scripts\       respaldo, prueba de recuperación y exportación de datos;
    instalar.ps1   instala o actualiza;
    INSTALACION.md la guía paso a paso.
  Requiere: .NET SDK 10 y Node.js (los mismos que para desarrollar), y haber hecho "npm install" en frontend.
#>
param([string]$Salida = (Join-Path $PSScriptRoot 'salida'))
$ErrorActionPreference = 'Stop'

$raiz = Split-Path $PSScriptRoot -Parent
# Letra de unidad en mayúscula: con "d:\" el build de Vite duplica React (ver frontend/vite.config.ts).
if ($raiz -match '^[a-z]:') { $raiz = $raiz.Substring(0, 1).ToUpper() + $raiz.Substring(1) }
$version = (& git -C $raiz rev-parse --short HEAD).Trim()
$cambios = & git -C $raiz status --porcelain -- backend frontend deploy
if ($cambios) { Write-Host 'Aviso: hay cambios sin commit; el paquete los incluye.' -ForegroundColor Yellow }
$nombre = "TrabajoSocial-$(Get-Date -Format 'yyyyMMdd')-$version"
$paquete = Join-Path $Salida $nombre
if (Test-Path $paquete) { throw "Ya existe $paquete. Bórrelo o cambie de versión antes de volver a publicar." }

Write-Host '== Pantallas (frontend)' -ForegroundColor Cyan
Push-Location (Join-Path $raiz 'frontend')
try {
    & npm run build
    if ($LASTEXITCODE -ne 0) { throw 'Falló el build del frontend.' }
}
finally { Pop-Location }

Write-Host '== Sistema (backend, autocontenido para Windows x64)' -ForegroundColor Cyan
& dotnet publish (Join-Path $raiz 'backend\src\TrabajoSocial.Api\TrabajoSocial.Api.csproj') `
    -c Release -r win-x64 --self-contained true -o (Join-Path $paquete 'app') -p:DebugType=None
if ($LASTEXITCODE -ne 0) { throw 'Falló dotnet publish.' }

Write-Host '== Armando el paquete' -ForegroundColor Cyan
& robocopy (Join-Path $raiz 'frontend\dist') (Join-Path $paquete 'app\wwwroot') /E /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw 'No se pudieron copiar las pantallas.' }
& robocopy (Join-Path $PSScriptRoot 'scripts') (Join-Path $paquete 'scripts') /E /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw 'No se pudieron copiar los scripts.' }
Copy-Item (Join-Path $PSScriptRoot 'instalar.ps1') $paquete
Copy-Item (Join-Path $PSScriptRoot 'INSTALACION.md') $paquete
Set-Content -Path (Join-Path $paquete 'VERSION.txt') -Value "Trabajo Social $nombre (commit $version)" -Encoding UTF8

$zip = "$paquete.zip"
Compress-Archive -Path (Join-Path $paquete '*') -DestinationPath $zip
Write-Host ''
Write-Host "Paquete listo: $zip" -ForegroundColor Green
Write-Host 'Cópielo a la máquina del instituto, descomprímalo y siga INSTALACION.md.'
