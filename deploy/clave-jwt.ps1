#Requires -Version 5.1
<#
.SYNOPSIS
  Genera una clave nueva para la variable Jwt__Key de MonsterASP y la copia al portapapeles, sin mostrarla.
      powershell -ExecutionPolicy Bypass -File .\deploy\clave-jwt.ps1
  Cambiar la clave cierra las sesiones abiertas: todos vuelven a iniciar sesión.
#>
$bytes = New-Object byte[] 48
$generador = [Security.Cryptography.RandomNumberGenerator]::Create()
try { $generador.GetBytes($bytes) } finally { $generador.Dispose() }
[Convert]::ToBase64String($bytes) | Set-Clipboard
Write-Host 'Clave copiada al portapapeles. En MonsterASP, péguela (Ctrl+V) como valor de Jwt__Key.' -ForegroundColor Green
