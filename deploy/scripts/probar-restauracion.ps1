#Requires -Version 5.1
#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Prueba mensual: comprueba que el último respaldo se puede recuperar de verdad.

.DESCRIPTION
      powershell -ExecutionPolicy Bypass -File C:\TrabajoSocial\scripts\probar-restauracion.ps1
      powershell -ExecutionPolicy Bypass -File C:\TrabajoSocial\scripts\probar-restauracion.ps1 -DesdeNube

  Recupera el respaldo en una base APARTE (TrabajoSocialDb_Prueba) y cuenta sus entrevistas y usuarios.
  La base real del sistema no se toca. La base de prueba se reemplaza en cada prueba; se puede abrir
  para revisar datos, pero no se usa para trabajar.
  -DesdeNube: descarga el respaldo más reciente de la nube (prueba también que la nube sirve).
  -Archivo: prueba un respaldo .7z en particular.
#>
param(
    [string]$Raiz = 'C:\TrabajoSocial',
    [switch]$DesdeNube,
    [string]$Archivo
)
. "$PSScriptRoot\comun.ps1"

$cfg = Read-Config $Raiz
$basePrueba = "$($cfg.BaseDatos)_Prueba"
if ($basePrueba -eq $cfg.BaseDatos) { throw 'La base de prueba no puede ser la base del sistema.' }

$descargado = $null
try {
    if ($DesdeNube) {
        $ultimo = & $cfg.Rclone lsf $cfg.DestinoNube --config $cfg.RcloneConfig --include 'TrabajoSocial-*.7z' |
            Sort-Object -Descending | Select-Object -First 1
        if (-not $ultimo) { throw "No hay respaldos en $($cfg.DestinoNube)." }
        $descargado = Join-Path $env:TEMP "prueba-$ultimo"
        & $cfg.Rclone copyto "$($cfg.DestinoNube.TrimEnd('/'))/$ultimo" $descargado --config $cfg.RcloneConfig
        if ($LASTEXITCODE -ne 0) { throw "No se pudo descargar $ultimo de la nube." }
        $Archivo = $descargado
        Write-Host "Descargado de la nube: $ultimo"
    }
    elseif (-not $Archivo) {
        $Archivo = (Get-ChildItem -Path $cfg.CarpetaRespaldos -Filter 'TrabajoSocial-*.7z' | Sort-Object Name -Descending |
            Select-Object -First 1).FullName
        if (-not $Archivo) { throw "No hay respaldos en $($cfg.CarpetaRespaldos)." }
    }

    Write-Host "Recuperando $(Split-Path $Archivo -Leaf) en la base $basePrueba (la base del sistema no se toca)..."
    Restore-RespaldoCifrado -Servidor $cfg.Servidor -Archivo $Archivo -Clave (Get-ClaveRespaldo $Raiz) -BaseDestino $basePrueba -Reemplazar

    $entrevistas = Invoke-Sql -Servidor $cfg.Servidor -BaseDatos $basePrueba -Sql 'SELECT COUNT(*) FROM dbo.SocialReports WHERE IsDeleted = 0'
    $usuarios = Invoke-Sql -Servidor $cfg.Servidor -BaseDatos $basePrueba -Sql 'SELECT COUNT(*) FROM security.Users WHERE IsDeleted = 0'
    $ultima = Invoke-Sql -Servidor $cfg.Servidor -BaseDatos $basePrueba -Sql "SELECT ISNULL(CONVERT(varchar(16), MAX(CreatedAt), 120), '-') FROM dbo.SocialReports"
    $mensaje = "Prueba de recuperación correcta ($(Split-Path $Archivo -Leaf)): $entrevistas entrevistas, $usuarios usuarios, última creada $ultima (UTC)."
    Write-Registro $cfg.CarpetaRespaldos $mensaje
    Write-Host 'Compare esos números con el sistema: deben coincidir con lo que había a la hora del respaldo.' -ForegroundColor Green
}
catch {
    Write-Registro $cfg.CarpetaRespaldos "Falló la prueba de recuperación: $($_.Exception.Message)" -Error
    exit 1
}
finally {
    if ($descargado -and (Test-Path $descargado)) { Remove-Item -Force $descargado }
}
