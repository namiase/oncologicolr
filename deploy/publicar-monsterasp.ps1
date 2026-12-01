#Requires -Version 5.1
<#
.SYNOPSIS
  Prepara Trabajo Social para subirlo a MonsterASP (se ejecuta en esta computadora de desarrollo).

.DESCRIPTION
  Primera vez: el sistema + una copia de la base de datos y del logo/membrete de esta computadora.
      powershell -ExecutionPolicy Bypass -File .\deploy\publicar-monsterasp.ps1 -CopiarBase
  Versiones nuevas: solo el sistema (los datos que ya están en MonsterASP no se tocan).
      powershell -ExecutionPolicy Bypass -File .\deploy\publicar-monsterasp.ps1

  Deja en deploy\salida\MonsterASP-<fecha>-<versión>\:
    sistema.zip          se sube en Websites > Files > Upload file y se descomprime (Unzip) en /wwwroot;
    TrabajoSocialDb.bak  (solo con -CopiarBase) se sube en Databases > Backups > Upload BAK file > Restore.
  Los pasos están en deploy\MONSTERASP.md.

  El paquete no lleva contraseñas: la cadena de conexión y la clave Jwt se cargan en el panel de MonsterASP
  (variables de entorno). El sistema va "portable" (sirve con el grupo de aplicaciones de 32 o de 64 bits) y con
  el recolector de memoria de estación de trabajo, que gasta menos RAM (el plan gratis da 256 MB).
  Requiere: .NET SDK 10 y Node.js (los de desarrollo), "npm install" hecho en frontend y, con -CopiarBase,
  acceso a la base con la cuenta de Windows actual.
#>
param(
    [switch]$CopiarBase,
    [string]$Servidor = 'localhost',
    [string]$BaseDatos = 'TrabajoSocialDb',
    [string]$Salida = (Join-Path $PSScriptRoot 'salida')
)
. "$PSScriptRoot\scripts\comun.ps1"

<# .zip con las rutas separadas por "/" (el Compress-Archive de Windows PowerShell usa "\", y otros
   descompresores no lo entienden) y sin carpeta de primer nivel: MonsterASP lo descomprime en /wwwroot. #>
function New-ZipDeCarpeta([string]$Carpeta, [string]$Zip) {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $base = (Resolve-Path $Carpeta).Path.TrimEnd('\') + '\'
    $flujo = [IO.File]::Open($Zip, [IO.FileMode]::CreateNew)
    $archivo = New-Object IO.Compression.ZipArchive($flujo, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($f in Get-ChildItem -Path $base -Recurse -File) {
            $entrada = $f.FullName.Substring($base.Length).Replace('\', '/')
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archivo, $f.FullName, $entrada, [IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    }
    finally { $archivo.Dispose(); $flujo.Dispose() }
}

$raiz = Split-Path $PSScriptRoot -Parent
# Letra de unidad en mayúscula: con "d:\" el build de Vite duplica React (ver frontend/vite.config.ts).
if ($raiz -match '^[a-z]:') { $raiz = $raiz.Substring(0, 1).ToUpper() + $raiz.Substring(1) }
$api = Join-Path $raiz 'backend\src\TrabajoSocial.Api'
$version = (& git -C $raiz rev-parse --short HEAD).Trim()
if (& git -C $raiz status --porcelain -- backend frontend) {
    Write-Host 'Aviso: hay cambios sin commit; el paquete los incluye.' -ForegroundColor Yellow
}
$nombre = "MonsterASP-$(Get-Date -Format 'yyyyMMdd-HHmm')-$version"
$paquete = Join-Path $Salida $nombre
if (Test-Path $paquete) { throw "Ya existe $paquete. Espere un minuto y vuelva a ejecutar." }
$sistema = Join-Path $paquete 'sistema'

Write-Host '== Pantallas (frontend)' -ForegroundColor Cyan
Push-Location (Join-Path $raiz 'frontend')
try {
    & npm run build
    if ($LASTEXITCODE -ne 0) { throw 'Falló el build del frontend.' }
}
finally { Pop-Location }

Write-Host '== Sistema (backend, portable para IIS)' -ForegroundColor Cyan
& dotnet publish (Join-Path $api 'TrabajoSocial.Api.csproj') -c Release -o $sistema `
    -p:DebugType=None -p:ServerGarbageCollection=false
if ($LASTEXITCODE -ne 0) { throw 'Falló dotnet publish.' }
& robocopy (Join-Path $raiz 'frontend\dist') (Join-Path $sistema 'wwwroot') /E /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw 'No se pudieron copiar las pantallas.' }

# Comprobaciones: IIS necesita web.config, y la configuración de desarrollo no debe viajar.
$webConfig = Join-Path $sistema 'web.config'
if (-not (Test-Path $webConfig)) { throw 'dotnet publish no generó web.config.' }
if (-not (Select-String -Path $webConfig -Pattern 'hostingModel="inprocess"' -Quiet)) {
    throw 'web.config no usa hostingModel="inprocess".'
}
foreach ($prohibido in 'appsettings.Development.json', 'appsettings.Production.json') {
    if (Test-Path (Join-Path $sistema $prohibido)) { throw "El paquete no debe llevar $prohibido." }
}

if ($CopiarBase) {
    Write-Host "== Copia de la base $BaseDatos" -ForegroundColor Cyan
    $conteo = (Invoke-SqlRows -Servidor $Servidor -BaseDatos $BaseDatos -Sql @"
SELECT (SELECT COUNT(*) FROM dbo.SocialReports WHERE IsDeleted = 0) AS Entrevistas,
       (SELECT COUNT(*) FROM security.Users WHERE IsDeleted = 0) AS Usuarios,
       (SELECT MAX(CreatedAt) FROM dbo.SocialReports WHERE IsDeleted = 0) AS Ultima
"@)[0]

    # SQL Server escribe la copia en su propia carpeta de respaldos; de ahí se pasa al paquete.
    # COPY_ONLY: no altera la cadena de respaldos de esta computadora.
    $temporal = Join-Path (Get-CarpetaBackupSql $Servidor) "$nombre.bak"
    $db = Format-SqlNombre $BaseDatos
    $destino = Format-SqlTexto $temporal
    Invoke-Sql -Servidor $Servidor -Sql "BACKUP DATABASE $db TO DISK = $destino WITH COPY_ONLY, INIT, CHECKSUM, NAME = N'Trabajo Social para MonsterASP';" | Out-Null
    Invoke-Sql -Servidor $Servidor -Sql "RESTORE VERIFYONLY FROM DISK = $destino WITH CHECKSUM;" | Out-Null
    Copy-Item $temporal (Join-Path $paquete "$BaseDatos.bak")
    try { Remove-Item $temporal -Force }
    catch { Write-Host "Aviso: no se pudo quitar la copia temporal $temporal; bórrela a mano." -ForegroundColor Yellow }

    # Logo y membrete: la base apunta a estos archivos.
    $uploads = Join-Path $api 'wwwroot\uploads'
    if (Test-Path $uploads) {
        & robocopy $uploads (Join-Path $sistema 'wwwroot\uploads') /E /XF .gitkeep /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw 'No se pudieron copiar el logo y el membrete.' }
    }
}

Write-Host '== Armando sistema.zip' -ForegroundColor Cyan
$zip = Join-Path $paquete 'sistema.zip'
New-ZipDeCarpeta $sistema $zip
Remove-Item -Recurse -Force $sistema
Set-Content -Path (Join-Path $paquete 'VERSION.txt') -Encoding UTF8 -Value "Trabajo Social $nombre (commit $version)"

Write-Host ''
Write-Host "Listo: $paquete" -ForegroundColor Green
Write-Host "  sistema.zip  ($('{0:N1}' -f ((Get-Item $zip).Length / 1MB)) MB)"
if ($CopiarBase) {
    Write-Host "  $BaseDatos.bak  ($('{0:N1}' -f ((Get-Item (Join-Path $paquete "$BaseDatos.bak")).Length / 1MB)) MB)"
    Write-Host "  La copia tiene $($conteo.Entrevistas) entrevistas y $($conteo.Usuarios) usuarios (última entrevista: $($conteo.Ultima))."
    Write-Host '  Desde ahora no cargue datos en esta computadora: no pasarían a MonsterASP.' -ForegroundColor Yellow
    Write-Host '  El .bak tiene datos de pacientes sin cifrar: bórrelo cuando la base esté restaurada en MonsterASP.' -ForegroundColor Yellow
}
Write-Host 'Siga deploy\MONSTERASP.md.'
