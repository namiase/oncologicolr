#Requires -Version 5.1
#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Instala o actualiza el sistema Trabajo Social en la máquina del instituto.

.DESCRIPTION
  Ejecutar como administrador desde la carpeta del paquete descomprimido (la que tiene app\ y scripts\):
      powershell -ExecutionPolicy Bypass -File .\instalar.ps1

  Primera vez:
    - copia el programa a C:\TrabajoSocial\app y los scripts a C:\TrabajoSocial\scripts;
    - crea la configuración secreta (conexión a la base y clave de las sesiones), que solo leen los
      administradores y el servicio;
    - pide la contraseña inicial del usuario "admin" (o, con -Respaldo, recupera los datos de una copia);
    - instala el servicio de Windows "Trabajo Social" (arranca solo con la máquina y se reinicia si falla);
    - lo arranca: el sistema crea la base de datos y la deja lista.
  Actualización (si el servicio ya existe):
    - hace un respaldo, detiene el servicio, reemplaza el programa y lo vuelve a arrancar. La base de datos,
      los archivos subidos (logo, membrete) y la configuración no se tocan; si la versión nueva trae
      cambios en la base, el sistema los aplica al arrancar (solo agregan, nunca borran).

.PARAMETER Servidor
  Instancia de SQL Server. Con SQL Server Express instalado con las opciones por defecto: localhost\SQLEXPRESS.
.PARAMETER Respaldo
  Solo en la primera instalación: archivo .7z (de exportar-base.ps1 o de un respaldo diario) cuyos datos se
  recuperan en la máquina nueva. Pide la clave con la que se cifró.
#>
param(
    [string]$Raiz = 'C:\TrabajoSocial',
    [string]$Servidor = 'localhost\SQLEXPRESS',
    [string]$BaseDatos = 'TrabajoSocialDb',
    [int]$Puerto = 5080,
    [string]$Respaldo
)
. "$PSScriptRoot\scripts\comun.ps1"

$app = Join-Path $Raiz 'app'
$uploads = Join-Path $app 'wwwroot\uploads'
$configProduccion = Join-Path $app 'appsettings.Production.json'
$servicio = Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue
$esActualizacion = [bool]$servicio

function Paso([string]$Texto) { Write-Host ''; Write-Host "== $Texto" -ForegroundColor Cyan }

# ---- 0. Comprobaciones ----
Paso 'Comprobando SQL Server'
try { $version = Invoke-Sql -Servidor $Servidor -Sql 'SELECT @@VERSION' }
catch {
    throw "No se pudo conectar a SQL Server en '$Servidor'. ¿Está instalado SQL Server Express (paso 2 de la guía)? " +
          "¿Ejecuta este script con el mismo usuario de Windows que instaló SQL Server? Detalle: $($_.Exception.Message)"
}
Write-Host (($version -split "`n")[0])
if (-not (Test-Path (Join-Path $PSScriptRoot 'app\TrabajoSocial.Api.exe'))) { throw 'Ejecute este script desde la carpeta del paquete (la que tiene app\ y scripts\).' }
if ($Respaldo -and $esActualizacion) { throw '-Respaldo solo se usa en la primera instalación.' }
if ($Respaldo -and -not (Test-Path $Respaldo)) { throw "No existe el archivo $Respaldo." }

# ---- 1. Actualización: respaldo previo y detener el servicio ----
if ($esActualizacion) {
    Paso 'Respaldo antes de actualizar'
    if (Test-Path (Get-RutaClave $Raiz)) {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Raiz 'scripts\respaldar.ps1') -Raiz $Raiz -SoloLocal
        if ($LASTEXITCODE -ne 0) { throw 'El respaldo previo falló: no se actualiza. Revise C:\TrabajoSocial\respaldos\registro.txt.' }
    }
    else {
        Write-Host 'Todavía no está configurado el respaldo automático (registrar-respaldo.ps1).' -ForegroundColor Yellow
        if ((Read-Host '¿Actualizar sin respaldo previo? (s/N)') -notmatch '^[sS]') { throw 'Actualización cancelada.' }
    }
    Paso 'Deteniendo el servicio'
    Stop-Service -Name $NombreServicio -Force
    (Get-Service -Name $NombreServicio).WaitForStatus('Stopped', [TimeSpan]::FromMinutes(1))
}

# ---- 2. Copiar el programa y los scripts ----
Paso "Copiando el programa a $app"
foreach ($carpeta in @($Raiz, $app, (Join-Path $Raiz 'scripts'), (Join-Path $Raiz 'herramientas'), $uploads)) {
    New-Item -ItemType Directory -Force -Path $carpeta | Out-Null
}
# /E copia todo sin borrar nada del destino; /XD uploads: los archivos subidos no se tocan.
& robocopy (Join-Path $PSScriptRoot 'app') $app /E /XD uploads /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "No se pudo copiar el programa (robocopy $LASTEXITCODE)." }
& robocopy (Join-Path $PSScriptRoot 'scripts') (Join-Path $Raiz 'scripts') /E /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "No se pudieron copiar los scripts (robocopy $LASTEXITCODE)." }
$guia = Join-Path $PSScriptRoot 'INSTALACION.md'
if (Test-Path $guia) { Copy-Item $guia $Raiz -Force }

# ---- 3. Configuración (solo la primera vez) ----
Set-CarpetaPrivada (Join-Path $Raiz 'config')
Set-CarpetaPrivada (Join-Path $Raiz 'respaldos')
$claveAdmin = $null
if (-not (Test-Path $configProduccion)) {
    Paso 'Creando la configuración'
    $bytes = New-Object byte[] 64
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $config = [ordered]@{
        Urls = "http://localhost:$Puerto"
        ConnectionStrings = @{ Default = "Server=$Servidor;Database=$BaseDatos;Trusted_Connection=True;TrustServerCertificate=True" }
        Jwt = @{ Key = [Convert]::ToBase64String($bytes) }
    }
    if (-not $Respaldo) {
        Write-Host 'Contraseña inicial del usuario "admin" (con letras y números). Al entrar por primera vez conviene cambiarla.'
        $claveAdmin = Read-ClaveConfirmada 'Contraseña inicial de admin (mínimo 12 caracteres)'
        $config.Seed = @{ AdminPassword = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($claveAdmin)) }
    }
    $config | ConvertTo-Json -Depth 4 | Set-Content -Path $configProduccion -Encoding UTF8
}
$configRespaldo = Get-RutaConfig $Raiz
if (-not (Test-Path $configRespaldo)) {
    [ordered]@{
        Servidor         = $Servidor
        BaseDatos        = $BaseDatos
        CarpetaApp       = $app
        CarpetaRespaldos = Join-Path $Raiz 'respaldos'
        CopiasLocales    = 14
        Rclone           = Join-Path $Raiz 'herramientas\rclone.exe'
        RcloneConfig     = Join-Path $Raiz 'config\rclone.conf'
        DestinoNube      = ''
    } | ConvertTo-Json | Set-Content -Path $configRespaldo -Encoding UTF8
}

# ---- 4. Servicio de Windows (solo la primera vez) ----
if (-not $esActualizacion) {
    Paso 'Instalando el servicio de Windows "Trabajo Social"'
    New-Service -Name $NombreServicio -DisplayName 'Trabajo Social' -StartupType Automatic `
        -BinaryPathName "`"$app\TrabajoSocial.Api.exe`"" `
        -Description 'Sistema de trabajo social (entrevistas preliminares y reportes). Se publica con Cloudflare Tunnel.' | Out-Null
    # Cuenta virtual propia del servicio: sin contraseña y sin permisos de administrador.
    & sc.exe config $NombreServicio obj= $CuentaServicio | Out-Null
    # Si se cae, Windows lo vuelve a arrancar al minuto.
    & sc.exe failure $NombreServicio reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
    if (-not [Diagnostics.EventLog]::SourceExists('TrabajoSocial.Api')) { New-EventLog -LogName Application -Source 'TrabajoSocial.Api' }
}

# Permisos: el servicio lee el programa, escribe solo en uploads y lee su configuración secreta.
& icacls $app /grant "${CuentaServicio}:(OI)(CI)RX" | Out-Null
& icacls $uploads /grant "${CuentaServicio}:(OI)(CI)M" | Out-Null
& icacls $configProduccion /inheritance:r /grant:r '*S-1-5-32-544:F' /grant:r '*S-1-5-18:F' /grant:r "${CuentaServicio}:R" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'No se pudieron poner los permisos de appsettings.Production.json.' }

# ---- 5. Datos de una copia (solo la primera vez, con -Respaldo) ----
if ($Respaldo) {
    Paso "Recuperando los datos de $(Split-Path $Respaldo -Leaf)"
    $clave = Read-Host -AsSecureString 'Clave con la que se cifró la copia'
    Restore-RespaldoCifrado -Servidor $Servidor -Archivo $Respaldo -BaseDestino $BaseDatos -UploadsDestino $uploads `
        -Clave ([Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($clave)))
    Write-Host 'Datos recuperados.' -ForegroundColor Green
}
Grant-AccesoServicio $Servidor $BaseDatos

# ---- 6. Arrancar y comprobar ----
Paso 'Arrancando el sistema'
Start-Service -Name $NombreServicio
$url = "http://localhost:$Puerto/"
$listo = $false
for ($i = 0; $i -lt 60 -and -not $listo; $i++) {
    Start-Sleep -Seconds 3
    if ((Get-Service -Name $NombreServicio).Status -ne 'Running') { break }
    try { $listo = (Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { }
}
if (-not $listo) {
    throw "El sistema no respondió en $url. Revise el Visor de eventos > Registros de Windows > Aplicación (origen TrabajoSocial.Api)."
}

if ($claveAdmin) {
    $admins = Invoke-Sql -Servidor $Servidor -BaseDatos $BaseDatos -Sql "SELECT COUNT(*) FROM security.Users WHERE Username = N'admin'"
    if ([int]$admins -gt 0) {
        # La contraseña inicial ya no hace falta en la configuración: se quita.
        $config = Get-Content $configProduccion -Raw -Encoding UTF8 | ConvertFrom-Json
        $config.PSObject.Properties.Remove('Seed')
        $config | ConvertTo-Json -Depth 4 | Set-Content -Path $configProduccion -Encoding UTF8
    }
}

Write-Host ''
Write-Host "Listo. En esta máquina, abra $url y entre con su usuario." -ForegroundColor Green
if (-not $esActualizacion) {
    Write-Host 'Siguientes pasos de la guía: acceso desde fuera (Cloudflare) y respaldo automático (registrar-respaldo.ps1).'
}
