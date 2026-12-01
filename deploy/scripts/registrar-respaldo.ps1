#Requires -Version 5.1
#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Deja programado el respaldo automático de Trabajo Social (se ejecuta una sola vez).

.DESCRIPTION
  Antes: instalar.ps1 ya se ejecutó, 7-Zip está instalado y rclone está configurado (pasos 5.1 y 5.2 de la guía).
      powershell -ExecutionPolicy Bypass -File C:\TrabajoSocial\scripts\registrar-respaldo.ps1 -DestinoNube "respaldo:nombre-del-bucket"

  1. Pide la clave de cifrado de los respaldos y la guarda protegida en esta máquina.
  2. Da a la cuenta SYSTEM permiso para respaldar la base (y nada más).
  3. Crea la tarea programada "Trabajo Social - Respaldo" a las horas indicadas (por defecto 12:30 y 18:00).
  4. Hace un primer respaldo de prueba y muestra el resultado.
#>
param(
    [string]$Raiz = 'C:\TrabajoSocial',
    [Parameter(Mandatory)] [string]$DestinoNube,
    [string[]]$Horas = @('12:30', '18:00')
)
. "$PSScriptRoot\comun.ps1"

$cfg = Read-Config $Raiz
Find-SieteZip | Out-Null
if (-not (Test-Path $cfg.Rclone)) { throw "No se encontró rclone en $($cfg.Rclone). Siga el paso 5.2 de la guía." }
if (-not (Test-Path $cfg.RcloneConfig)) { throw "No existe $($cfg.RcloneConfig). Configure rclone (paso 5.2 de la guía)." }

Write-Host "Comprobando el acceso a $DestinoNube ..."
& $cfg.Rclone lsf $DestinoNube --config $cfg.RcloneConfig --max-depth 1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "rclone no puede entrar a $DestinoNube. Revise el nombre del remoto y del bucket o carpeta." }

# Guarda el destino en la configuración.
$cfg.DestinoNube = $DestinoNube
$cfg | ConvertTo-Json | Set-Content -Path (Get-RutaConfig $Raiz) -Encoding UTF8

# 1. Clave de cifrado.
if (Test-Path (Get-RutaClave $Raiz)) {
    $respuesta = Read-Host 'Ya hay una clave de respaldo guardada. ¿Cambiarla? (s/N)'
    $cambiar = $respuesta -match '^[sS]'
} else { $cambiar = $true }
if ($cambiar) {
    Write-Host ''
    Write-Host 'IMPORTANTE: anote esta clave en papel y guárdela FUERA de esta máquina.' -ForegroundColor Yellow
    Write-Host 'Sin ella los respaldos no se pueden abrir, ni siquiera desde la nube.' -ForegroundColor Yellow
    Save-ClaveRespaldo (Read-ClaveConfirmada 'Clave de cifrado de los respaldos (mínimo 12 caracteres)') $Raiz
    Write-Host 'Clave guardada.' -ForegroundColor Green
}

# 2. Registro en el Visor de eventos y permisos de SYSTEM en SQL Server.
if (-not [Diagnostics.EventLog]::SourceExists('TrabajoSocial.Respaldo')) {
    New-EventLog -LogName Application -Source 'TrabajoSocial.Respaldo'
}
$system = Format-SqlTexto 'NT AUTHORITY\SYSTEM'
Invoke-Sql -Servidor $cfg.Servidor -Sql @"
IF SUSER_ID($system) IS NULL CREATE LOGIN [NT AUTHORITY\SYSTEM] FROM WINDOWS;
ALTER SERVER ROLE [dbcreator] ADD MEMBER [NT AUTHORITY\SYSTEM];
"@ | Out-Null
Invoke-Sql -Servidor $cfg.Servidor -BaseDatos $cfg.BaseDatos -Sql @"
IF DATABASE_PRINCIPAL_ID($system) IS NULL CREATE USER [NT AUTHORITY\SYSTEM] FOR LOGIN [NT AUTHORITY\SYSTEM];
ALTER ROLE [db_backupoperator] ADD MEMBER [NT AUTHORITY\SYSTEM];
"@ | Out-Null

# 3. Tarea programada.
$nombreTarea = 'Trabajo Social - Respaldo'
$accion = New-ScheduledTaskAction -Execute 'powershell.exe' `
    -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$Raiz\scripts\respaldar.ps1`" -Raiz `"$Raiz`""
$disparadores = $Horas | ForEach-Object { New-ScheduledTaskTrigger -Daily -At $_ }
$principal = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
# StartWhenAvailable: si la máquina estaba apagada a la hora indicada, respalda al encender.
$opciones = New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Hours 2) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $nombreTarea -Action $accion -Trigger $disparadores -Principal $principal -Settings $opciones `
    -Description 'Respaldo cifrado de la base de Trabajo Social, guardado en la máquina y en la nube.' -Force | Out-Null
Write-Host "Tarea '$nombreTarea' programada a las $($Horas -join ' y ')." -ForegroundColor Green

# 4. Primer respaldo, con la misma cuenta (SYSTEM) que usará la tarea.
Write-Host 'Haciendo un primer respaldo de prueba...'
Start-ScheduledTask -TaskName $nombreTarea
do { Start-Sleep -Seconds 3 } while ((Get-ScheduledTask -TaskName $nombreTarea).State -eq 'Running')
$resultado = (Get-ScheduledTaskInfo -TaskName $nombreTarea).LastTaskResult
Get-Content (Join-Path $cfg.CarpetaRespaldos 'registro.txt') -Tail 3 -Encoding UTF8 -ErrorAction SilentlyContinue
if ($resultado -eq 0) {
    Write-Host 'Listo: el respaldo funciona. Revise en la nube que aparezca el archivo TrabajoSocial-*.7z.' -ForegroundColor Green
} else {
    Write-Host "El respaldo de prueba falló (código $resultado). Revise $($cfg.CarpetaRespaldos)\registro.txt." -ForegroundColor Red
    exit 1
}
