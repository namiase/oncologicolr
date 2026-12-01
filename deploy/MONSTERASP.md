# Publicar Trabajo Social en MonsterASP

El sistema queda en `https://<su-sitio>.runasp.net`, con la base de datos en el SQL Server de MonsterASP. Se arma en la computadora de desarrollo y se sube desde el panel (<https://admin.monsterasp.net>). No hace falta instalar nada más.

| Archivo | Qué es | Dónde se sube |
|---|---|---|
| `TrabajoSocialDb.bak` | Copia de la base de esta computadora (usuarios, entrevistas, catálogos, configuración) | *Databases → su base → Backups* |
| `sistema.zip` | El sistema (pantallas y API), con el logo y el membrete | *Websites → su sitio → Files* |

> **Antes de empezar:** confirme con el instituto que los datos de los pacientes pueden quedar en un servidor externo (MonsterASP está en Europa).

---

## 1. Armar el paquete (en esta computadora)

En la carpeta del proyecto, en PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\deploy\publicar-monsterasp.ps1 -CopiarBase
```

Deja `deploy\salida\MonsterASP-<fecha>-<versión>\` con `sistema.zip` y `TrabajoSocialDb.bak`, y muestra cuántas entrevistas y usuarios lleva la copia.

**Desde ese momento no cargue datos en esta computadora:** no pasarían a MonsterASP. Si hace falta, vuelva a armar el paquete justo antes del paso 2.

## 2. Base de datos

1. En el panel: **Databases**. Si todavía no tiene una base, cree una **MSSQL**.
2. Abra la base → **Backups** → **Upload BAK file** → elija `TrabajoSocialDb.bak`.
3. En la fila del archivo, **Restore**. Deje marcado *Create a safety backup of the current data first*, marque *I understand that all current data will be replaced.* y pulse **Restore backup**. El avance se ve en **Backup jobs**.
4. En la misma base, **Users** → **Connection string** → copie la de **Local access**. Es la que usa el sitio (la de *Remote access* es para conectarse desde fuera).

## 3. Sitio web

1. En el panel: **Websites**. Si no tiene un sitio, créelo. Anote su dirección `….runasp.net`.
2. Abra el sitio → **Scripting**:
   - **ASP.NET / .NET**: .NET moderno (ASP.NET Core), no *.NET Framework 4.x*.
   - Modelo de hospedaje: **InProcess**. Pulse **Save**.
3. **Scripting → Environment variables**. Agregue dos variables (**Name** y **Value**, luego **Add**):

   | Name | Value |
   |---|---|
   | `ConnectionStrings__Default` | La cadena *Local access* del paso 2.4 |
   | `Jwt__Key` | Una clave nueva: en esta computadora ejecute `powershell -ExecutionPolicy Bypass -File .\deploy\clave-jwt.ps1` y pegue (Ctrl+V) |

   Ninguna de las dos va dentro del paquete ni se comparte por chat. Al terminar, pulse **Restart application**.

## 4. Subir el sistema

1. En el sitio → **Files** → **Upload file** → elija `sistema.zip`.
2. En la fila del archivo, **Unzip**: carpeta de destino **`/wwwroot`**, marque **Overwrite existing files in the target** y **Restart application pool before extracting**.

## 5. Probar

1. Abra `https://<su-sitio>.runasp.net`. **Si con `https://` no abre**, pida a soporte (ticket) que active HTTPS para su sitio gratis. Hasta entonces no inicie sesión: la contraseña viajaría sin cifrar.
2. Inicie sesión con su usuario y contraseña de siempre: los usuarios vienen en la copia de la base.
3. Revise que *Consultar* muestre las mismas entrevistas, que un PDF se descargue y que aparezcan el logo y el membrete.
4. Si el sitio no abre o da error 500: sitio → **Logs** → **ASP.NET Core debug** (errores al arrancar) y **Event logs**. Lo más común es una variable del paso 3 mal escrita.
5. Borre el `.bak` de `deploy\salida`: tiene datos de pacientes sin cifrar.

---

## Respaldos

El plan gratis **no** hace respaldos automáticos. Hágalos usted, al menos una vez por semana y siempre antes de actualizar:

1. **Databases → su base → Backups → Create BAK file**. Cuando aparezca en *Backup files*, **Download**.
2. Cifre el archivo con 7-Zip: clic derecho → *7-Zip → Añadir al archivo…* → formato **7z**, escriba una **contraseña** (AES-256) y marque *Cifrar nombres de archivo*. Borre el `.bak` sin cifrar.
3. Guarde el `.7z` fuera de la computadora (Google Drive, un pendrive). Anote la contraseña en papel.

El logo y el membrete se recuperan bajando `/wwwroot/wwwroot/uploads` por *Files* o FTP.

## Versiones nuevas del sistema: automático desde GitHub

Cada cambio que llega a la rama `main` de GitHub se publica solo con [.github/workflows/publicar-monsterasp.yml](../.github/workflows/publicar-monsterasp.yml):
1. corre las pruebas del backend y el build y lint del frontend; si algo falla, no publica nada;
2. sube el sistema con Web Deploy, sin borrar nada del servidor;
3. comprueba que el sitio responda.

Se configura una sola vez:

1. **MonsterASP:** sitio → **Deploy** → **Visual Studio access** → **WebDeploy** en **Enabled**. Ahí están el *Login* (`site…`) y la *Password* (**Show**).
2. **GitHub:** repositorio → **Settings** → **Secrets and variables** → **Actions** → **New repository secret**, dos veces:
   - `MONSTERASP_SITIO`: el *Login* (por ejemplo `site112962`).
   - `MONSTERASP_CLAVE`: la *Password*. Escríbala usted; si tiene una coma, cámbiela primero en el panel.

El avance de cada publicación se ve en la pestaña **Actions** del repositorio; también se puede lanzar a mano con **Run workflow**. Haga un respaldo (sección anterior) antes de subir cambios grandes.

## Versiones nuevas del sistema: a mano (si GitHub no está disponible)

1. Primero, un respaldo (sección anterior).
2. Arme el paquete **sin** `-CopiarBase`:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\deploy\publicar-monsterasp.ps1
   ```

3. Suba `sistema.zip` igual que en el paso 4. Los cambios de la base se aplican solos al arrancar (solo agregan, nunca borran).

**Nunca vuelva a restaurar un `.bak` de esta computadora** después de empezar a usar MonsterASP: reemplazaría todos los datos cargados allá.

## Si hay que salir de MonsterASP

Con el último `.bak` descargado, el sistema se puede instalar en la máquina del instituto ([INSTALACION.md](INSTALACION.md)) o en otro hosting con SQL Server. Una copia solo se puede restaurar en un SQL Server **de la misma versión o más nuevo** que el de MonsterASP: use SQL Server Express 2025 o más nuevo.
