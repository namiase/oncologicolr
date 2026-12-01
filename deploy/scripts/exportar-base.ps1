#Requires -Version 5.1
<#
.SYNOPSIS
  Saca una copia cifrada de la base desde OTRA computadora (por ejemplo, la de desarrollo), para
  llevar los datos a la máquina del instituto con: instalar.ps1 -Respaldo <archivo.7z>.

.DESCRIPTION
  Ejecutar como administrador en la computadora donde están los datos:
      powershell -ExecutionPolicy Bypass -File .\scripts\exportar-base.ps1 -Servidor localhost -Salida D:\Respaldo
  Pide una clave: la misma que se escribirá al instalar. Solo lee la base: no cambia nada.
  -Uploads: carpeta wwwroot\uploads del sistema en esa computadora (logo y membrete), si se quieren llevar.
#>
param(
    [string]$Servidor = 'localhost',
    [string]$BaseDatos = 'TrabajoSocialDb',
    [Parameter(Mandatory)] [string]$Salida,
    [string]$Uploads
)
. "$PSScriptRoot\comun.ps1"

$clave = Read-ClaveConfirmada 'Clave para cifrar la copia (mínimo 12 caracteres)'
$texto = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($clave))
$archivo = New-RespaldoCifrado -Servidor $Servidor -BaseDatos $BaseDatos -CarpetaSalida $Salida -Clave $texto -Uploads $Uploads
Write-Host "Copia lista: $archivo" -ForegroundColor Green
Write-Host 'Llévela a la máquina del instituto (memoria USB) y use la misma clave al instalar.'
