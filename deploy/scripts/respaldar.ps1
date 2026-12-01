#Requires -Version 5.1
<#
.SYNOPSIS
  Respaldo diario de Trabajo Social: copia cifrada de la base y de los archivos subidos, guardada en
  C:\TrabajoSocial\respaldos y subida a la nube.

.DESCRIPTION
  Lo ejecuta la tarea programada "Trabajo Social - Respaldo" (ver registrar-respaldo.ps1). También se
  puede ejecutar a mano, como administrador:
      powershell -ExecutionPolicy Bypass -File C:\TrabajoSocial\scripts\respaldar.ps1
  -SoloLocal: no sube a la nube (lo usa instalar.ps1 antes de actualizar el sistema).

  Cada respaldo:
    1. copia la base con BACKUP DATABASE y comprueba que la copia se puede leer;
    2. la comprime junto con los archivos subidos y la cifra con AES-256 (7-Zip);
    3. la sube a la nube con rclone (Backblaze B2 o Google Drive);
    4. deja en la máquina solo las últimas copias (CopiasLocales en config\respaldo.json).
  Lo que pasa queda en respaldos\registro.txt y en el Visor de eventos (Aplicación, TrabajoSocial.Respaldo).
#>
param(
    [string]$Raiz = 'C:\TrabajoSocial',
    [switch]$SoloLocal
)
. "$PSScriptRoot\comun.ps1"

$cfg = Read-Config $Raiz
$carpeta = $cfg.CarpetaRespaldos
New-Item -ItemType Directory -Force -Path $carpeta | Out-Null

try {
    $archivo = New-RespaldoCifrado -Servidor $cfg.Servidor -BaseDatos $cfg.BaseDatos -CarpetaSalida $carpeta `
        -Clave (Get-ClaveRespaldo $Raiz) -Uploads (Join-Path $cfg.CarpetaApp 'wwwroot\uploads')
    $tamano = '{0:N1} MB' -f ((Get-Item $archivo).Length / 1MB)
    Write-Registro $carpeta "Respaldo creado: $(Split-Path $archivo -Leaf) ($tamano)."

    if (-not $SoloLocal -and $cfg.DestinoNube) {
        & $cfg.Rclone copy $archivo $cfg.DestinoNube --config $cfg.RcloneConfig --retries 5 --low-level-retries 10
        if ($LASTEXITCODE -ne 0) { throw "rclone no pudo subir el respaldo a $($cfg.DestinoNube) (código $LASTEXITCODE)." }
        # Comprueba que el archivo quedó en la nube.
        $enNube = & $cfg.Rclone lsf $cfg.DestinoNube --config $cfg.RcloneConfig --include (Split-Path $archivo -Leaf)
        if (-not $enNube) { throw "El respaldo no aparece en $($cfg.DestinoNube) después de subirlo." }
        Write-Registro $carpeta "Respaldo subido a $($cfg.DestinoNube)."
    }

    # Copias locales: se conservan las más recientes (las anteriores siguen en la nube).
    Get-ChildItem -Path $carpeta -Filter 'TrabajoSocial-*.7z' | Sort-Object Name -Descending |
        Select-Object -Skip ([int]$cfg.CopiasLocales) | Remove-Item -Force

    Set-Content -Path (Join-Path $carpeta 'ultimo-respaldo.txt') -Encoding UTF8 -Value (
        "Último respaldo correcto: $(Get-Date -Format 'dd/MM/yyyy HH:mm')`r`nArchivo: $(Split-Path $archivo -Leaf)`r`n" +
        $(if ($SoloLocal -or -not $cfg.DestinoNube) { 'Solo en esta máquina.' } else { "También en la nube: $($cfg.DestinoNube)" }))
    exit 0
}
catch {
    Write-Registro $carpeta "Falló el respaldo: $($_.Exception.Message)" -Error
    exit 1
}
