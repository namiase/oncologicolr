# Funciones comunes de los scripts de instalación y respaldo de Trabajo Social.
# Se cargan con:  . "$PSScriptRoot\comun.ps1"
# Requieren Windows PowerShell 5.1 (viene con Windows): usan System.Data.SqlClient, sin instalar nada.

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'

$script:RaizPorDefecto = 'C:\TrabajoSocial'
$script:NombreServicio = 'TrabajoSocial'
$script:CuentaServicio = "NT SERVICE\$script:NombreServicio"

function Get-RutaConfig([string]$Raiz = $script:RaizPorDefecto) { Join-Path $Raiz 'config\respaldo.json' }

<# Configuración de los respaldos (la crea instalar.ps1). #>
function Read-Config([string]$Raiz = $script:RaizPorDefecto) {
    $ruta = Get-RutaConfig $Raiz
    if (-not (Test-Path $ruta)) { throw "No existe $ruta. Ejecute primero instalar.ps1." }
    Get-Content $ruta -Raw -Encoding UTF8 | ConvertFrom-Json
}

<# Ejecuta SQL en el servidor con la cuenta de Windows actual. Devuelve el primer valor (o $null). #>
function Invoke-Sql {
    param(
        [Parameter(Mandatory)] [string]$Servidor,
        [Parameter(Mandatory)] [string]$Sql,
        [string]$BaseDatos = 'master',
        [int]$Timeout = 1800
    )
    $cn = New-Object System.Data.SqlClient.SqlConnection "Server=$Servidor;Database=$BaseDatos;Integrated Security=True;Connect Timeout=20"
    try {
        $cn.Open()
        $cmd = $cn.CreateCommand()
        $cmd.CommandText = $Sql
        $cmd.CommandTimeout = $Timeout
        return $cmd.ExecuteScalar()
    }
    finally { $cn.Dispose() }
}

<# Ejecuta una consulta y devuelve las filas (DataRow). #>
function Invoke-SqlRows {
    param(
        [Parameter(Mandatory)] [string]$Servidor,
        [Parameter(Mandatory)] [string]$Sql,
        [string]$BaseDatos = 'master'
    )
    $cn = New-Object System.Data.SqlClient.SqlConnection "Server=$Servidor;Database=$BaseDatos;Integrated Security=True;Connect Timeout=20"
    try {
        $cn.Open()
        $cmd = $cn.CreateCommand()
        $cmd.CommandText = $Sql
        $cmd.CommandTimeout = 600
        $tabla = New-Object System.Data.DataTable
        $tabla.Load($cmd.ExecuteReader())
        return , $tabla.Rows
    }
    finally { $cn.Dispose() }
}

function Test-BaseExiste([string]$Servidor, [string]$BaseDatos) {
    [int](Invoke-Sql -Servidor $Servidor -Sql "SELECT COUNT(*) FROM sys.databases WHERE name = N'$BaseDatos'") -gt 0
}

<# Nombre entre corchetes y literal N'...' seguros para SQL (los nombres vienen de la configuración). #>
function Format-SqlNombre([string]$Nombre) { '[' + $Nombre.Replace(']', ']]') + ']' }
function Format-SqlTexto([string]$Texto) { "N'" + $Texto.Replace("'", "''") + "'" }

<#
  Da a la cuenta del servicio (NT SERVICE\TrabajoSocial) acceso a SQL Server:
  - si la base no existe: permiso para crearla (el sistema la crea al arrancar y queda como dueño);
  - si ya existe (por ejemplo, recuperada de un respaldo): usuario dueño (db_owner) de esa base.
#>
function Grant-AccesoServicio([string]$Servidor, [string]$BaseDatos) {
    $login = Format-SqlTexto $script:CuentaServicio
    $nombre = Format-SqlNombre $script:CuentaServicio
    Invoke-Sql -Servidor $Servidor -Sql "IF SUSER_ID($login) IS NULL CREATE LOGIN $nombre FROM WINDOWS;" | Out-Null
    if (-not (Test-BaseExiste $Servidor $BaseDatos)) {
        Invoke-Sql -Servidor $Servidor -Sql "ALTER SERVER ROLE [dbcreator] ADD MEMBER $nombre;" | Out-Null
        return
    }
    $db = Format-SqlNombre $BaseDatos
    Invoke-Sql -Servidor $Servidor -BaseDatos $BaseDatos -Sql @"
IF (SELECT ISNULL(SUSER_SNAME(owner_sid), N'') FROM sys.databases WHERE name = DB_NAME()) <> $login
   AND DATABASE_PRINCIPAL_ID($login) IS NULL
    CREATE USER $nombre FOR LOGIN $nombre;
IF DATABASE_PRINCIPAL_ID($login) IS NOT NULL
    ALTER ROLE [db_owner] ADD MEMBER $nombre;
"@ | Out-Null
}

<# Deja una carpeta accesible solo para Administradores y SYSTEM (más las cuentas indicadas). #>
function Set-CarpetaPrivada([string]$Ruta, [string[]]$Lectores = @()) {
    New-Item -ItemType Directory -Force -Path $Ruta | Out-Null
    # S-1-5-32-544 = Administradores, S-1-5-18 = SYSTEM (por SID: funciona con Windows en cualquier idioma).
    $argumentos = @($Ruta, '/inheritance:r', '/grant:r', '*S-1-5-32-544:(OI)(CI)F', '/grant:r', '*S-1-5-18:(OI)(CI)F')
    foreach ($lector in $Lectores) { $argumentos += @('/grant:r', "${lector}:(OI)(CI)RX") }
    & icacls @argumentos | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No se pudieron poner los permisos de $Ruta." }
}

# ---- Clave de cifrado de los respaldos ----
# Se guarda cifrada con DPAPI de la máquina: solo se puede leer en ESTA computadora y el archivo solo lo
# leen Administradores y SYSTEM. Si la computadora se pierde, hace falta la clave anotada en papel.

function Get-RutaClave([string]$Raiz = $script:RaizPorDefecto) { Join-Path $Raiz 'config\clave-respaldo.bin' }

function Save-ClaveRespaldo([securestring]$Clave, [string]$Raiz = $script:RaizPorDefecto) {
    Add-Type -AssemblyName System.Security
    $texto = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($Clave))
    $cifrado = [Security.Cryptography.ProtectedData]::Protect(
        [Text.Encoding]::UTF8.GetBytes($texto), $null, [Security.Cryptography.DataProtectionScope]::LocalMachine)
    [IO.File]::WriteAllBytes((Get-RutaClave $Raiz), $cifrado)
}

function Get-ClaveRespaldo([string]$Raiz = $script:RaizPorDefecto) {
    $ruta = Get-RutaClave $Raiz
    if (-not (Test-Path $ruta)) { throw "No hay clave de respaldo guardada. Ejecute registrar-respaldo.ps1." }
    Add-Type -AssemblyName System.Security
    $bytes = [Security.Cryptography.ProtectedData]::Unprotect(
        [IO.File]::ReadAllBytes($ruta), $null, [Security.Cryptography.DataProtectionScope]::LocalMachine)
    [Text.Encoding]::UTF8.GetString($bytes)
}

function Read-ClaveConfirmada([string]$Mensaje) {
    while ($true) {
        $a = Read-Host -AsSecureString $Mensaje
        $b = Read-Host -AsSecureString 'Escríbala otra vez para confirmar'
        $ta = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($a))
        $tb = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($b))
        if ($ta.Length -lt 12) { Write-Host 'Use al menos 12 caracteres.' -ForegroundColor Yellow; continue }
        if ($ta -ne $tb) { Write-Host 'No coinciden. Intente de nuevo.' -ForegroundColor Yellow; continue }
        return $a
    }
}

<# 7-Zip: comprime y cifra con AES-256 (también los nombres de los archivos). #>
function Find-SieteZip {
    foreach ($ruta in @("$env:ProgramFiles\7-Zip\7z.exe", "${env:ProgramFiles(x86)}\7-Zip\7z.exe")) {
        if ($ruta -and (Test-Path $ruta)) { return $ruta }
    }
    $cmd = Get-Command 7z.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw 'No se encontró 7-Zip. Instálelo desde https://www.7-zip.org (paso 5.2 de la guía).'
}

<# Carpeta de respaldos de la instancia: SQL Server siempre puede escribir y leer ahí. #>
function Get-CarpetaBackupSql([string]$Servidor) {
    $ruta = Invoke-Sql -Servidor $Servidor -Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(400))"
    if (-not $ruta) { throw 'No se pudo leer la carpeta de respaldos de SQL Server.' }
    $ruta
}

<#
  Respaldo completo y cifrado: copia de la base (verificada) + archivos subidos (logo, membrete),
  en un solo .7z con AES-256. Devuelve la ruta del .7z.
#>
function New-RespaldoCifrado {
    param(
        [Parameter(Mandatory)] [string]$Servidor,
        [Parameter(Mandatory)] [string]$BaseDatos,
        [Parameter(Mandatory)] [string]$CarpetaSalida,
        [Parameter(Mandatory)] [string]$Clave,
        [string]$Uploads
    )
    $sieteZip = Find-SieteZip
    $fecha = Get-Date -Format 'yyyyMMdd-HHmm'
    $temporal = Join-Path (Get-CarpetaBackupSql $Servidor) "TrabajoSocial-$fecha"
    New-Item -ItemType Directory -Force -Path $temporal | Out-Null
    $bak = Join-Path $temporal "$BaseDatos.bak"
    try {
        $db = Format-SqlNombre $BaseDatos
        $destino = Format-SqlTexto $bak
        Invoke-Sql -Servidor $Servidor -Sql "BACKUP DATABASE $db TO DISK = $destino WITH INIT, CHECKSUM, NAME = N'Trabajo Social $fecha';" | Out-Null
        # Comprueba que la copia se puede leer completa (no restaura nada).
        Invoke-Sql -Servidor $Servidor -Sql "RESTORE VERIFYONLY FROM DISK = $destino WITH CHECKSUM;" | Out-Null

        $contenido = @($bak)
        if ($Uploads -and (Test-Path $Uploads)) { $contenido += $Uploads }
        New-Item -ItemType Directory -Force -Path $CarpetaSalida | Out-Null
        $archivo = Join-Path $CarpetaSalida "TrabajoSocial-$fecha.7z"
        & $sieteZip a -t7z -mx=7 -mhe=on "-p$Clave" $archivo @contenido | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "7-Zip no pudo crear $archivo (código $LASTEXITCODE)." }
        & $sieteZip t "-p$Clave" $archivo | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "El archivo $archivo no pasó la prueba de 7-Zip." }
        return $archivo
    }
    finally {
        # La copia sin cifrar no se deja en el disco: solo queda el .7z.
        if (Test-Path $temporal) { Remove-Item -Recurse -Force $temporal }
    }
}

<#
  Recupera una copia .bak (que SQL Server pueda leer) en la base indicada, con sus archivos en las
  carpetas por defecto de la instancia. Sin -Reemplazar, nunca pisa una base que ya existe.
#>
function Restore-BaseDesdeBak {
    param(
        [Parameter(Mandatory)] [string]$Servidor,
        [Parameter(Mandatory)] [string]$Bak,
        [Parameter(Mandatory)] [string]$BaseDestino,
        [switch]$Reemplazar
    )
    if ((Test-BaseExiste $Servidor $BaseDestino) -and -not $Reemplazar) {
        throw "La base $BaseDestino ya existe en $Servidor. No se reemplaza."
    }
    $desde = Format-SqlTexto $Bak
    $datos = Invoke-Sql -Servidor $Servidor -Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(400))"
    $logs = Invoke-Sql -Servidor $Servidor -Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(400))"
    $mover = @()
    $n = 0
    foreach ($fila in (Invoke-SqlRows -Servidor $Servidor -Sql "RESTORE FILELISTONLY FROM DISK = $desde")) {
        $sufijo = if ($n -eq 0) { '' } else { "_$n" }
        $ruta = if ($fila.Type -eq 'L') { Join-Path $logs "${BaseDestino}_log$sufijo.ldf" } else { Join-Path $datos "$BaseDestino$sufijo.mdf" }
        $mover += "MOVE $(Format-SqlTexto $fila.LogicalName) TO $(Format-SqlTexto $ruta)"
        $n++
    }
    $opciones = @('CHECKSUM') + $mover + $(if ($Reemplazar) { @('REPLACE') } else { @() })
    Invoke-Sql -Servidor $Servidor -Sql "RESTORE DATABASE $(Format-SqlNombre $BaseDestino) FROM DISK = $desde WITH $($opciones -join ', ');" | Out-Null
}

<#
  Recupera una base desde un respaldo .7z con el nombre indicado. No reemplaza nunca una base que ya
  existe, salvo que se pida con -Reemplazar (solo lo usa la prueba mensual, sobre su base de prueba).
  Si se indica -UploadsDestino, copia también los archivos subidos (sin pisar los que ya existan).
#>
function Restore-RespaldoCifrado {
    param(
        [Parameter(Mandatory)] [string]$Servidor,
        [Parameter(Mandatory)] [string]$Archivo,
        [Parameter(Mandatory)] [string]$Clave,
        [Parameter(Mandatory)] [string]$BaseDestino,
        [switch]$Reemplazar,
        [string]$UploadsDestino
    )
    if ((Test-BaseExiste $Servidor $BaseDestino) -and -not $Reemplazar) {
        throw "La base $BaseDestino ya existe en $Servidor. No se reemplaza: recupere el respaldo en otra base o en una instalación nueva."
    }
    $sieteZip = Find-SieteZip
    $temporal = Join-Path (Get-CarpetaBackupSql $Servidor) ("restaurar-" + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    try {
        & $sieteZip x -y "-p$Clave" "-o$temporal" $Archivo | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'No se pudo abrir el respaldo: revise la clave o el archivo.' }
        $bak = Get-ChildItem -Path $temporal -Filter '*.bak' -Recurse | Select-Object -First 1
        if (-not $bak) { throw 'El respaldo no contiene la copia de la base (.bak).' }
        Restore-BaseDesdeBak -Servidor $Servidor -Bak $bak.FullName -BaseDestino $BaseDestino -Reemplazar:$Reemplazar

        if ($UploadsDestino) {
            $uploads = Get-ChildItem -Path $temporal -Directory -Filter 'uploads' -Recurse | Select-Object -First 1
            if ($uploads) {
                New-Item -ItemType Directory -Force -Path $UploadsDestino | Out-Null
                # /XC /XN /XO: no reemplaza archivos que ya existan en el destino.
                & robocopy $uploads.FullName $UploadsDestino /E /XC /XN /XO /NFL /NDL /NJH /NJS /NP | Out-Null
            }
        }
    }
    finally {
        if (Test-Path $temporal) { Remove-Item -Recurse -Force $temporal }
    }
}

<# Registro de actividad de los respaldos (archivo de texto y Visor de eventos). #>
function Write-Registro([string]$Carpeta, [string]$Mensaje, [switch]$Error) {
    $linea = '{0}  {1}  {2}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), ($(if ($Error) { 'ERROR' } else { 'OK   ' })), $Mensaje
    Add-Content -Path (Join-Path $Carpeta 'registro.txt') -Value $linea -Encoding UTF8
    Write-Host $linea -ForegroundColor $(if ($Error) { 'Red' } else { 'Gray' })
    try {
        if ([Diagnostics.EventLog]::SourceExists('TrabajoSocial.Respaldo')) {
            Write-EventLog -LogName Application -Source 'TrabajoSocial.Respaldo' -EventId $(if ($Error) { 1001 } else { 1000 }) `
                -EntryType $(if ($Error) { 'Error' } else { 'Information' }) -Message $Mensaje
        }
    }
    catch { }
}
