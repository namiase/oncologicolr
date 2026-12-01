# Instalar Trabajo Social en la máquina del instituto

Esta guía instala el sistema en una computadora del instituto, le da una dirección web pública con HTTPS y deja programado un respaldo diario, cifrado, en la máquina y en la nube.

**Cómo queda:**

```
 Trabajadoras sociales (dentro o fuera del instituto)
        │  https://trabajosocial.su-dominio.org
        ▼
 Cloudflare  ── da la dirección, el HTTPS y (opcional) pide un código por correo
        │  túnel (no se abre ningún puerto del router)
        ▼
 Máquina del instituto
   ├─ Servicio "Trabajo Social"  (el sistema, http://localhost:5080)
   ├─ SQL Server Express          (la base de datos)
   └─ Respaldo 12:30 y 18:00 ──► C:\TrabajoSocial\respaldos  +  Backblaze B2 (nube)
```

Todos entran por la dirección `https://…`, también desde dentro del instituto. `http://localhost:5080` solo funciona en la propia máquina y sirve para comprobar que el sistema está encendido.

---

## Lo que se necesita

| Qué | Para qué | Costo |
|---|---|---|
| Computadora del instituto | Ejecuta el sistema y la base. Windows 10/11 **Pro** o Windows Server, 8 GB de RAM, disco SSD, internet, encendida en horario de trabajo. | — |
| SQL Server 2022 Express (o más nuevo) | La base de datos. Hasta 10 GB por base; hoy ocupa unos 16 MB. | Gratis |
| 7-Zip | Comprime y cifra los respaldos (AES-256). | Gratis |
| rclone | Sube los respaldos a la nube. | Gratis |
| Cuenta de Cloudflare + un dominio | La dirección pública con HTTPS. | Cuenta gratis; dominio ≈ US$10 al año |
| Cuenta de Backblaze B2 | Guarda los respaldos en la nube. | 10 GB gratis |
| El paquete `TrabajoSocial-<fecha>-<versión>.zip` | El sistema listo para instalar (paso 1). | — |

> **Antes de empezar:** confirme con el instituto que se pueden guardar en la nube los respaldos (cifrados) con datos de pacientes.

---

## Paso 0. Preparar la computadora

1. Windows al día (Configuración → Windows Update) y el antivirus (Microsoft Defender) activo.
2. **Cifrado del disco:** active BitLocker (Panel de control → Cifrado de unidad BitLocker). Guarde la clave de recuperación fuera de la máquina.
3. Una cuenta de Windows **administradora** con contraseña fuerte, solo para instalar y mantener. Si alguien usa la máquina a diario, que sea con otra cuenta sin permisos de administrador.
4. Energía: que la computadora **no se suspenda** (Configuración → Sistema → Energía → Suspender: Nunca).
5. No usar esta máquina para correo ni para navegar.

## Paso 1. Armar el paquete (en la computadora de desarrollo)

En la carpeta del proyecto, en PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\deploy\publicar.ps1
```

Deja el paquete en `deploy\salida\TrabajoSocial-<fecha>-<versión>.zip`. Ya incluye todo lo necesario: la máquina del instituto **no** necesita instalar .NET ni Node.js.

## Paso 2. Instalar SQL Server Express (en la máquina del instituto)

1. Descargue **SQL Server 2022 Express** (o más nuevo) desde <https://www.microsoft.com/sql-server/sql-server-downloads> → *Express* → *Descargar ahora*.
2. Elija la instalación **Básica** y acepte los valores por defecto. La instancia queda como `localhost\SQLEXPRESS`.
3. Haga la instalación con la **misma cuenta de Windows** con la que ejecutará `instalar.ps1`: esa cuenta queda como administradora de SQL Server.

## Paso 3. Instalar el sistema

1. Copie el `.zip` a la máquina (memoria USB) y descomprímalo, por ejemplo en `C:\Instalar\`.
2. Abra **PowerShell como administrador** (clic derecho → *Ejecutar como administrador*) y entre a la carpeta descomprimida:

   ```powershell
   cd C:\Instalar\TrabajoSocial-<fecha>-<versión>
   powershell -ExecutionPolicy Bypass -File .\instalar.ps1
   ```

3. El script pide la **contraseña inicial del usuario `admin`** (al menos 12 caracteres, con letras y números). Después:
   - copia el sistema a `C:\TrabajoSocial\app`;
   - crea la configuración secreta, que solo leen los administradores y el servicio;
   - instala el servicio de Windows **Trabajo Social**, que arranca solo con la máquina y se reinicia si falla;
   - crea la base de datos.
4. Compruebe: en esa máquina abra <http://localhost:5080> y entre con `admin`. Cambie la contraseña desde el menú de usuario.

**¿Quiere llevar los datos que ya tiene en su computadora** (usuarios, trabajadoras sociales, entrevistas, logo)? En vez del punto 2:

1. En **su** computadora, como administrador, saque una copia cifrada. El script solo lee la base, no cambia nada:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\deploy\scripts\exportar-base.ps1 -Servidor localhost -Salida D:\Copia -Uploads .\backend\src\TrabajoSocial.Api\wwwroot\uploads
   ```

2. Lleve el `.7z` a la máquina del instituto e instale indicando la copia (pide la clave que usó al exportar):

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\instalar.ps1 -Respaldo C:\Instalar\TrabajoSocial-<fecha>.7z
   ```

   Se entra con los mismos usuarios y contraseñas que en su computadora.

## Paso 4. Dirección pública con Cloudflare

Los nombres de los menús de Cloudflare pueden variar un poco; si no encuentra uno, búsquelo por la palabra en inglés que va entre paréntesis.

1. **Dominio.** En <https://dash.cloudflare.com>: *Registro de dominios (Domain Registration) → Registrar dominios*. Compre uno, por ejemplo `iolr-social.org`. Si ya tiene un dominio en otro proveedor, use *Agregar un dominio (Add a domain)* y cambie los *nameservers* como indica Cloudflare.
2. **Programa del túnel.** En la máquina del instituto, en PowerShell como administrador:

   ```powershell
   winget install --id Cloudflare.cloudflared
   ```

3. **Crear el túnel.** En Cloudflare: *Zero Trust → Redes (Networks) → Túneles (Tunnels) → Crear túnel (Create a tunnel) → Cloudflared*. Póngale de nombre `trabajosocial` y elija **Windows**. Cloudflare muestra un comando como `cloudflared.exe service install eyJh…`. **Ese código es secreto**: ejecútelo usted en la máquina del instituto (PowerShell como administrador) y no lo comparta. El túnel queda como servicio de Windows y arranca solo.
4. **Dirección.** En el mismo túnel, en *Nombres de host públicos (Public Hostname) → Agregar*:
   - Subdominio: `trabajosocial`; Dominio: el suyo.
   - Tipo de servicio: **HTTP**; URL: `localhost:5080`.
5. **Pruebe** desde un teléfono con datos móviles (fuera de la red del instituto): `https://trabajosocial.su-dominio.org`.
6. **Candado extra (recomendado):** *Zero Trust → Access → Aplicaciones (Applications) → Agregar (Add) → Autoalojada (Self-hosted)*.
   - Dominio de la aplicación: `trabajosocial.su-dominio.org`.
   - Política: *Permitir (Allow)*, con *Incluir (Include) → Correos (Emails)*: los correos de las trabajadoras sociales y de quien administre el sistema.
   - Método de inicio: *Código de un solo uso (One-time PIN)*.

   Antes de la pantalla de inicio de sesión del sistema, Cloudflare pedirá el correo y enviará un código. Es gratis hasta 50 personas. Para dar acceso a alguien nuevo, agregue su correo a la política.

## Paso 5. Respaldo diario en la nube

### 5.1 Backblaze B2

1. Cree una cuenta en <https://www.backblaze.com> (*B2 Cloud Storage*).
2. *Buckets → Create a Bucket*:
   - Nombre único, por ejemplo `iolr-trabajosocial-respaldos`.
   - *Files in Bucket are:* **Private**.
   - *Object Lock:* **Enable**.
3. En la configuración del bucket:
   - *Object Lock → Default retention*: **30 días**. Durante esos días nadie puede borrar ni cambiar un respaldo, ni siquiera alguien que tome control de la máquina.
   - *Lifecycle Settings*: que borre los archivos de más de 90 días. Así no se pasa de los 10 GB gratis; cada respaldo pesa pocos MB.
4. *Application Keys → Add a New Application Key*:
   - Nombre: `rclone-trabajosocial`.
   - Acceso solo a ese bucket, tipo *Read and Write*.
   - Copie el **keyID** y la **applicationKey**: la segunda se muestra una sola vez.

### 5.2 7-Zip y rclone (en la máquina del instituto)

1. Instale **7-Zip** (64 bits) desde <https://www.7-zip.org>.
2. Descargue **rclone** para Windows (Intel/AMD 64 bits) desde <https://rclone.org/downloads/>. Del `.zip`, copie solo `rclone.exe` a `C:\TrabajoSocial\herramientas\`.
3. En PowerShell como administrador, configure la conexión. Escriba usted las claves; no las comparta:

   ```powershell
   C:\TrabajoSocial\herramientas\rclone.exe config --config C:\TrabajoSocial\config\rclone.conf
   ```

   Responda: `n` (nuevo) → nombre `respaldo` → tipo `b2` → *account*: el keyID → *key*: la applicationKey → el resto, Enter (valores por defecto) → `q` para salir.

4. Compruebe que ve su bucket:

   ```powershell
   C:\TrabajoSocial\herramientas\rclone.exe lsd respaldo: --config C:\TrabajoSocial\config\rclone.conf
   ```

*Alternativa:* Google Drive (15 GB gratis). En rclone elija el tipo `drive` e inicie sesión en el navegador. Protege menos: quien tome control de la máquina podría borrar esas copias.

### 5.3 Programar el respaldo

```powershell
powershell -ExecutionPolicy Bypass -File C:\TrabajoSocial\scripts\registrar-respaldo.ps1 -DestinoNube "respaldo:iolr-trabajosocial-respaldos"
```

1. Pide la **clave de cifrado de los respaldos**. **Anótela en papel y guárdela fuera de la máquina.** Sin ella, los respaldos no se pueden abrir, ni siquiera desde la nube.
2. Programa la tarea **Trabajo Social - Respaldo** a las 12:30 y a las 18:00. Si la máquina estaba apagada a esa hora, respalda al encenderla. Para cambiar los horarios, agregue por ejemplo `-Horas 13:00,19:00`.
3. Hace un primer respaldo de prueba. Al final, compruebe en Backblaze (*Browse Files*) que apareció el archivo `TrabajoSocial-<fecha>.7z`.

Cada respaldo:
- copia la base y comprueba que la copia se puede leer;
- la cifra junto con el logo y el membrete;
- la sube a la nube.

En la máquina quedan las últimas 14 copias, en `C:\TrabajoSocial\respaldos`.

## Paso 6. Revisiones

| Cuándo | Qué |
|---|---|
| Cada semana | Abrir `C:\TrabajoSocial\respaldos\ultimo-respaldo.txt` y ver que la fecha sea de hoy o de ayer. El detalle está en `registro.txt`, junto a ese archivo. |
| Cada mes | Prueba de recuperación desde la nube (abajo). |
| Cada mes | Windows Update. |

**Prueba de recuperación** (PowerShell como administrador):

```powershell
powershell -ExecutionPolicy Bypass -File C:\TrabajoSocial\scripts\probar-restauracion.ps1 -DesdeNube
```

- Descarga el último respaldo y lo recupera en una base **aparte**, `TrabajoSocialDb_Prueba`. La base real no se toca.
- Muestra cuántas entrevistas y usuarios tiene. Compárelos con el sistema.

## Paso 7. Instalar una versión nueva

1. En la computadora de desarrollo: `publicar.ps1` (paso 1).
2. En la máquina del instituto: descomprima el `.zip` nuevo y ejecute `instalar.ps1` igual que en el paso 3.

El script ve que el sistema ya está instalado y hace esto:
- un respaldo;
- detiene el sistema;
- reemplaza el programa;
- lo vuelve a arrancar. Si la versión trae cambios en la base, se aplican solos; nunca borran datos.

La base, el logo, el membrete y la configuración no se tocan. El sistema queda sin servicio cerca de un minuto: conviene hacerlo fuera del horario de atención.

---

## Si algo sale mal

**La máquina se dañó, la robaron o la hackearon:**

1. En otra computadora: pasos 0 y 2.
2. Descargue el último respaldo desde Backblaze: *Browse Files* → el `TrabajoSocial-<fecha>.7z` más reciente.
3. Instale con esa copia. Le pedirá la clave anotada en papel:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\instalar.ps1 -Respaldo C:\Instalar\TrabajoSocial-<fecha>.7z
   ```

4. Paso 4.3: instale el túnel en la máquina nueva. Si la anterior fue hackeada, en Cloudflare **borre el conector** de la máquina vieja o cree un túnel nuevo.
5. Paso 5: configure rclone y registre el respaldo. Si la máquina fue hackeada, cree en Backblaze una **clave de aplicación nueva** y borre la anterior.
6. Si fue un ataque: desde *Configuración → Usuarios*, cambie la contraseña de todas las cuentas.

Se pierde, como máximo, lo cargado desde el último respaldo: medio día.

**El sistema no abre:**
- En la máquina: *Servicios* (`services.msc`) → **Trabajo Social** debe estar *En ejecución*. Si no, clic derecho → *Iniciar*.
- Los errores quedan en el *Visor de eventos → Registros de Windows → Aplicación*, origen `TrabajoSocial.Api`.
- Si `http://localhost:5080` abre pero la dirección pública no, revise el servicio `cloudflared` y el túnel en Cloudflare (debe decir *Healthy*).

**El respaldo falló:** el motivo está en `C:\TrabajoSocial\respaldos\registro.txt`. Lo más común:
- la máquina sin internet: la copia local se hizo igual, y la siguiente se sube;
- la clave de Backblaze vencida o borrada: vuelva al paso 5.2.

Para reintentar a mano:

```powershell
powershell -ExecutionPolicy Bypass -File C:\TrabajoSocial\scripts\respaldar.ps1
```

---

## Dónde queda cada cosa

| Carpeta / archivo | Contenido |
|---|---|
| `C:\TrabajoSocial\app` | El sistema. `appsettings.Production.json` tiene la conexión a la base y la clave de las sesiones; solo lo leen los administradores y el servicio. |
| `C:\TrabajoSocial\app\wwwroot\uploads` | Logo y membrete subidos desde *Empresa y logo*. |
| `C:\TrabajoSocial\respaldos` | Respaldos cifrados (`.7z`), `registro.txt` y `ultimo-respaldo.txt`. Solo administradores. |
| `C:\TrabajoSocial\config` | Configuración de los respaldos, conexión de rclone y clave de cifrado protegida. Solo administradores. |
| `C:\TrabajoSocial\scripts` | Respaldo, registro del respaldo, prueba de recuperación y exportación. |
| `C:\TrabajoSocial\herramientas` | `rclone.exe`. |

## Seguridad que ya trae el sistema

- Contraseñas guardadas con hash; límite de intentos de inicio de sesión y bloqueo de cuentas.
- Cierre de sesión tras 30 minutos sin uso y como máximo a las 12 horas.
- La sesión viaja en una cookie que el navegador no deja leer a ningún script.
- Permisos por perfil en cada pantalla y en el servidor.
- El sistema solo escucha en la propia máquina (`localhost`): desde la red solo se llega por el túnel de Cloudflare, con HTTPS.
- El servicio corre con una cuenta propia sin permisos de administrador.
