# TrabajoSocial

Sistema web de trabajo social para la atención de pacientes oncológicos y sus familias.

- **Backend:** ASP.NET Core 10 (LTS), EF Core 10 Code First y SQL Server.
- **Frontend:** React 19, TypeScript, Vite y Tailwind CSS v4.

## Requisitos

| Herramienta | Versión |
|---|---|
| .NET SDK | 10.0.x |
| Node.js | 20 o superior (probado con 24) |
| SQL Server | Instancia local (`localhost`) con autenticación de Windows |

## Puesta en marcha

### 1. Secretos del backend

Los secretos no se guardan en el repositorio. Se configuran una sola vez con `dotnet user-secrets`:

```bash
cd backend
dotnet user-secrets set "Jwt:Key" "<clave-aleatoria-de-al-menos-32-caracteres>" --project src/TrabajoSocial.Api
dotnet user-secrets set "Seed:AdminPassword" "<contraseña-inicial-del-admin>" --project src/TrabajoSocial.Api
dotnet user-secrets list --project src/TrabajoSocial.Api   # para consultarlos
```

La cadena de conexión de desarrollo está en `src/TrabajoSocial.Api/appsettings.Development.json`:

```
Server=localhost;Database=TrabajoSocialDb;Trusted_Connection=True;TrustServerCertificate=True
```

### 2. API

```bash
cd backend
dotnet run --project src/TrabajoSocial.Api   # http://localhost:5080
```

En Development, al arrancar, la API:

- aplica las migraciones;
- carga los datos iniciales: estatus, perfiles, menús, permisos, el usuario `admin` y algunos catálogos base de Venezuela.

La documentación interactiva de la API (Scalar) está en `http://localhost:5080/scalar`.

### 3. Frontend

```bash
cd frontend
npm install
npm run dev   # http://localhost:5173
```

Vite redirige `/api` y `/uploads` a la API, así que en desarrollo no hace falta configurar CORS.

Inicie sesión con el usuario `admin` y la contraseña definida en `Seed:AdminPassword`.

## Arquitectura

```
backend/
  src/
    TrabajoSocial.Domain          Entidades y constantes (sin dependencias)
    TrabajoSocial.Application     DTOs, servicios, reglas de negocio, IRepository<T>
    TrabajoSocial.Infrastructure  EF Core (DbContext, configuraciones, migraciones),
                                  repositorio, JWT, hash de contraseñas, seeder
    TrabajoSocial.Api             Controllers, autorización por permisos, errores (ProblemDetails)
  tests/TrabajoSocial.UnitTests   xUnit + SQLite en memoria con la DI real
frontend/src/
  components/ui                   Componentes base (Button, Input, Modal, Pagination…)
  components/crud                 CRUD genérico reutilizable (CrudManager)
  components/layout               Layout, sidebar con logo, guards de sesión y permisos
  features/*                      Una carpeta por módulo (auth, dashboard, master-tables…)
```

### Datos

- **Auditoría:** todas las entidades heredan de `BaseEntity`, con `Id`, `CreatedAt/By`, `UpdatedAt/By` e `IsDeleted`. Un interceptor de EF Core completa estos campos automáticamente.
- **Fechas:** se guardan en UTC.
- **Borrado lógico:** un `DELETE` marca `IsDeleted = 1` y asigna el estatus *Eliminado*. Un filtro global oculta esos registros.
- **Unicidad:** los índices únicos se filtran por `IsDeleted = 0`, así que un nombre eliminado se puede volver a usar.
- **Esquemas SQL:**
  - `security`: usuarios, perfiles, menús, permisos y refresh tokens.
  - `catalog`: estatus y tablas maestras.
  - `dbo`: datos del negocio.
- **Datos de referencia precargados:** se cargan solos en el primer arranque, tardan unos 7 segundos y vienen de fuentes oficiales.

  | Catálogo | Contenido | Fuente |
  |---|---|---|
  | Países | 249, con Venezuela, Colombia y Brasil primero | ISO 3166-1 y CLDR |
  | Venezuela | 25 estados y 335 municipios | — |
  | Colombia | 33 departamentos y 1.122 municipios y áreas no municipalizadas | DANE |
  | Brasil | 27 estados y 5.571 municipios | IBGE |
  | Listas | Religiones, profesiones y oficios | — |

  - Cada paquete se aplica **una sola vez** y queda registrado en `dbo.SeedHistory`, así que lo que el administrador modifique o elimine después no se sobrescribe.
  - Los archivos están en `Infrastructure/Persistence/Seed/Data`. Para regenerarlos, ver `backend/tools/seed-data`.

### Autenticación, sesión y seguridad

| Elemento | Política |
|---|---|
| Access token (JWT) | 15 min, solo en memoria del navegador. Lleva el Id de sesión (`sid`). |
| Refresh token | Cookie `HttpOnly; Secure; SameSite=Strict`, guardado como hash SHA-256 y rotado en cada uso. |
| Inactividad | 30 min (`Session:IdleTimeoutMinutes`). Aviso 2 min antes y cierre automático. |
| Duración máxima | 12 h por sesión aunque haya actividad (`Session:AbsoluteTimeoutHours`). |
| Cerrar sesión | Invalida **al instante** el access token: el API rechaza su `sid` aunque no haya vencido. |
| Contraseñas | PBKDF2 (100.000 iteraciones). Bloqueo de 15 min tras 5 intentos y límite de 10 logins/min por IP. El bloqueo solo impide entrar: no cierra sesiones ya abiertas, y la respuesta es la misma que con una contraseña incorrecta. |
| Clave temporal | La contraseña que asigna un administrador (alta o restablecimiento) debe cambiarse al entrar. Hasta entonces el API rechaza todo lo demás (403). |

**Cómo se renueva el token sin saturar el API**

- La actividad (mouse, teclado, scroll, touch) se detecta en el navegador, sin llamadas al servidor.
- El token se renueva **una vez por ciclo de 15 min y solo si hubo actividad**. Una pestaña inactiva no hace ninguna llamada. Como referencia, 500 usuarias activas generan unas 0,6 peticiones por segundo.
- Las pestañas del mismo navegador comparten la sesión (`BroadcastChannel`): solo una renueva, y cerrar sesión en una cierra todas.
- El servidor aplica los 30 minutos por su cuenta: si nadie renovó la sesión en ese tiempo (por ejemplo, se cerró el navegador), la rechaza.

**Revocación en memoria**

- La lista de sesiones cerradas vive en memoria (`ISessionRevocationStore`), así que validar cada petición no consulta la base de datos.
- Una sesión cerrada se mantiene en la lista lo que dura un access token, más la tolerancia de reloj y un margen. Se agrega solo cuando el cierre se guardó en la base de datos.
- Al reiniciar, el API la recarga desde `security.UserSessions`. Si la base de datos no responde, reintenta, y si no lo logra, el API no arranca: arrancar con la lista vacía volvería a aceptar sesiones cerradas.
- Si se despliegan varias instancias del API, hay que reemplazarla por una implementación distribuida (por ejemplo, Redis).

**Otras protecciones**

- El tiempo de respuesta del login no revela si un usuario existe: siempre se calcula un hash.
- Cabeceras de seguridad en el API: CSP, `X-Frame-Options`, `nosniff`, `Referrer-Policy` y `Cache-Control: no-store` en `/api`.
- El build del frontend incluye una CSP que solo permite scripts propios.
- Permisos por perfil y menú (`RoleMenu`), validados en el API con `[HasPermission(...)]`.

**Instalación en el instituto:** guía paso a paso en [deploy/INSTALACION.md](deploy/INSTALACION.md). `deploy/publicar.ps1` arma el paquete e `instalar.ps1` lo instala o actualiza. El resultado:

- un servicio de Windows que sirve el API y las pantallas, solo en `localhost`;
- SQL Server Express;
- una dirección pública con Cloudflare Tunnel;
- un respaldo diario cifrado, en la máquina y en Backblaze B2.

**Publicación en MonsterASP (hosting .NET con SQL Server):** guía en [deploy/MONSTERASP.md](deploy/MONSTERASP.md). `deploy/publicar-monsterasp.ps1` arma `sistema.zip` (portable, para IIS de 32 o 64 bits) y, con `-CopiarBase`, una copia `.bak` de la base local. La cadena de conexión y `Jwt__Key` van como variables de entorno en el panel, nunca en el paquete. Cada push a `main` se publica solo con el flujo de GitHub Actions [publicar-monsterasp.yml](.github/workflows/publicar-monsterasp.yml) (pruebas, build, Web Deploy sin borrar archivos del servidor); necesita los secretos `MONSTERASP_SITIO` y `MONSTERASP_CLAVE`.

**Checklist de producción** (lo que ya resuelve esa instalación)

1. **HTTPS obligatorio**, con certificado válido. Sin él, la contraseña viaja sin cifrar. Lo da Cloudflare Tunnel. El API envía HSTS cuando la petición llega por HTTPS.
2. **Cabeceras de seguridad de las pantallas:** en producción las sirve el propio API (`SecurityHeaders.AppCsp`). Son las mismas que `vite.config.ts`, más `frame-ancestors 'none'`; si cambia una, hay que cambiar la otra.
3. **IP real de cada cliente, para el límite de logins:** `UseForwardedHeaders` acepta `X-Forwarded-For` y `X-Forwarded-Proto` solo desde la propia máquina (cloudflared).
4. **Secretos** (`Jwt:Key`, cadena de conexión): van en `appsettings.Production.json`. Lo crea `instalar.ps1` y solo lo leen los administradores y la cuenta del servicio; nunca va en `appsettings.json`.
5. **Migraciones y datos iniciales:** el API los aplica al arrancar, en todos los ambientes. Las migraciones son solo aditivas.

### Usuarios

En *Configuración → Usuarios* (permiso `USERS`) se pueden crear, editar y eliminar cuentas, filtrarlas por perfil o estatus y vincularlas con una trabajadora social (una por usuario).

| Acción | Efecto |
|---|---|
| Crear | Exige una contraseña inicial que cumpla la política (mínimo 8 caracteres, letras y números, sin contener el nombre de usuario). Es temporal: el usuario debe cambiarla en su primer ingreso. El nombre de usuario se guarda en minúsculas y no se puede cambiar. |
| Cambiar perfil o estatus | Cierra de inmediato las sesiones del usuario, que debe volver a entrar con sus nuevos permisos. |
| Restablecer contraseña | Asigna una temporal, desbloquea la cuenta y cierra sus sesiones. El usuario debe cambiarla al entrar. |
| Desbloquear | Quita el bloqueo por intentos fallidos. |
| Autorizar para crear administradores (botón de escudo) | Solo lo ve el administrador principal, en las filas de administradores. Cierra las sesiones del usuario para que entre con el permiso nuevo. |
| Cambiar contraseña (botón de llave del encabezado) | Cada usuario cambia la suya. Su sesión actual sigue abierta y se cierran las de otros equipos. |

**Protecciones:**

- Nadie puede eliminarse, desactivarse ni cambiar su propio perfil.
- Jerarquía de administradores (`AdminTier`; el API la valida y la pantalla oculta lo que no se puede hacer):

  | Nivel | Quién es | Qué puede hacer con otras cuentas |
  |---|---|---|
  | Administrador principal | El que creó el sistema (`admin` del seeder; hay uno solo, columna `IsSuperAdmin`). | Todo, incluido autorizar a otros administradores. Nadie más puede modificarlo, eliminarlo, desbloquearlo ni cambiarle la contraseña; él mismo solo edita su nombre y correo, y cambia su contraseña con "Cambiar contraseña". |
  | Administrador autorizado | Un administrador al que el principal autorizó (`CanManageAdministrators`). | Crear administradores y gestionar las cuentas de los administradores normales. A otro autorizado solo lo gestiona el principal. |
  | Administrador | Perfil Administrador sin autorización. | Gestionar los usuarios que no son administradores. No ve el perfil Administrador al crear o editar. |

- Como el principal no se puede desactivar ni eliminar, el sistema nunca se queda sin un administrador activo.
- Iniciar sesión no cuenta como edición: el último acceso y los intentos fallidos no cambian "modificado por" (propiedades marcadas con `[NotAudited]`).
- El nombre de usuario y el correo no se pueden repetir, sin importar mayúsculas o espacios. El correo es opcional, y varias cuentas pueden quedar sin correo.

### Tema claro / oscuro

El botón de sol/luna del encabezado (también presente en el login) alterna el tema.

- **Elección:** se recuerda en el navegador. Si nunca se eligió, se sigue la preferencia del sistema operativo.
- **Implementación:** la escala neutra (`slate`) se redefine en `html.dark`, en `index.css`. Así los componentes se adaptan solos, y solo los tonos de marca y de estado llevan variantes `dark:`.
- **Arranque:** `public/theme-init.js` aplica el tema antes de dibujar la página. Es un archivo propio (no un script en línea) para cumplir la CSP.

### Tablas maestras (CRUD genérico)

Cada catálogo tiene su propia tabla, que hereda de `CatalogEntity` (`Code`, `Name`, `Description`, `SortOrder`, `StatusId`). Un único `CatalogsController` atiende todos los catálogos en `/api/catalogs/{key}`. En el frontend, un único `<CrudManager>` sirve para todos.

Para **agregar un catálogo nuevo**:

1. **Entidad:** créela en `Domain/Entities/Catalogs/Catalogs.cs`, por ejemplo `public class Etnia : CatalogEntity;`. Si depende de otro catálogo, use `HierarchicalCatalogEntity<TPadre>`.
2. **Configuración EF y `DbSet`:** agregue una configuración de una línea en `CatalogConfigurations.cs` y el `DbSet` en `AppDbContext`.
3. **Registro:** agréguelo en `Application/Catalogs/CatalogRegistry.cs`.
4. **Migración:** genérela y aplíquela:

   ```bash
   dotnet ef migrations add AgregarEtnia -p src/TrabajoSocial.Infrastructure -s src/TrabajoSocial.Api -o Persistence/Migrations
   ```

No hace falta código de frontend: la pantalla aparece sola en *Configuración → Tablas maestras*.

### Informes (Entrevista preliminar)

En el menú, *Entrevista preliminar* se despliega en dos opciones:

| Opción | Ruta | Permiso | Qué hace |
|---|---|---|---|
| Consultar | `/informes` | `CONSULT_REPORTS` (ver) | **Informes registrados**: búsqueda al escribir (historia, nombre o cédula), rangos de **fecha de ingreso** y de **fecha de creación** (vacío = todos; la creación se toma en la hora del equipo), columna *Creado*, paginación y, por fila, **ver** el informe, descargar el PDF y editar. El botón **Nuevo** lleva a Crear. |
| Ver | `/informes/{id}` | `CONSULT_REPORTS` (ver) | El informe **se muestra en el sistema** (el PDF de 2 hojas dentro de la página), con **Descargar PDF**, **Editar**, **Historial** y **Nueva entrevista**. Un administrador elige ahí quién firma el PDF (solo para el PDF). Aquí se llega al guardar, al crear o al editar. |
| Crear | `/informes/nuevo` | `CREATE_REPORT` (crear; editar usa su permiso de editar) | La trabajadora social llena en pantalla la **Entrevista preliminar** del formulario en papel, en 4 pasos (Paciente, Contacto y trabajo, Familia, Evaluación social). **Guardar y ver informe** guarda y abre el informe en el sistema: un **PDF de 2 hojas tamaño Carta**, con las mismas secciones y en el mismo orden, listo para imprimir o descargar. |

El grupo `PRELIMINARY_INTERVIEW` no tiene ruta. Los menús y sus permisos los crea y alinea `DbSeeder` al iniciar la API (el antiguo "Crear informe" pasó a ser *Crear* dentro del grupo). La lista, el detalle y el PDF de la API piden `CONSULT_REPORTS`; crear y editar, `CREATE_REPORT`. En la barra lateral, `SECTION_GROUPS` (`components/layout/Sidebar.tsx`) indica qué grupos se muestran como sección con título (*Configuración*); los demás se despliegan al hacer clic.

**Contenido**

- **Hoja 1, identificación del paciente:** historia clínica, fecha de ingreso, datos personales, nacimiento (lugar, país, estado, fecha y edad), dirección, seguridad social (IVSS y otros), trabajo y familiares o conocidos.
- **Hoja 2, evaluación social:** en este orden, áreas socioeconómica, físico ambiental, psicosocial y médico social; servicios a que refieren, observaciones y la firma de la trabajadora social tratante (nombre, C.I., Nº ANTS y colegio).
- **Datos:** se guardan en `dbo.SocialReports`. Los catálogos se referencian por FK: religión, sexo, estado civil, grado de instrucción, profesión u oficio, parentesco, país y estado.
- **Localidad** (paso *Paciente*, junto a la dirección de habitación): ciudad o sector donde vive, hasta 40 caracteres. No está en el formulario en papel ni se imprime en la entrevista: es la columna *Localidad* de la [relación diaria Admisión](#reportes-relación-diaria-admisión) (`SocialReports.Locality`, migración `ReportLocality`).
- **Obligatorios:** historia clínica, fecha de ingreso, apellidos, nombres, **sexo**, **fecha de nacimiento** y **tipo de condición**. Los tres últimos los pide la relación por vulnerabilidad (ver [Reportes](#reportes-relación-por-vulnerabilidad)).
- **Mayúscula inicial:** al salir del campo, los apellidos, los nombres y el nombre de cada familiar llevan mayúscula al inicio de cada palabra ("maría josé pérez de la cruz" → "María José Pérez de la Cruz"; las partículas de, del, la, las, los, y quedan como se escribieron si no van al inicio). Los demás textos (lugar de nacimiento, direcciones, localidad, trabajo, otros, las áreas, servicios y observaciones) llevan mayúscula en la primera letra; si empiezan con un número ("23 de Enero") no cambian. Solo se toca la primera letra, nunca el resto. La API lo aplica también al guardar (`Application/Common/TextCase.cs`, copiado en `frontend/src/lib/textCase.ts`). Lo mismo con los nombres y apellidos de las trabajadoras sociales y el nombre completo de los usuarios ("fernando enrique castros manuel" → "Fernando Enrique Castros Manuel"). Historia clínica, pasaporte y cédula no cambian.
- **Sexo** tiene buscador aunque la lista sea corta: al escribir "m" o "f" sobre el campo se filtra y Enter elige. En todas las listas, las opciones que empiezan por lo escrito (o cuyo código es justo eso) van primero.
- **Tipo de condición** (paso *Evaluación social*, **de último**, porque se sabe al terminar la entrevista): P pobreza, PE pobreza extrema o NA no aplica. No está en el formulario en papel y no se imprime en la entrevista; se guarda en `SocialReports.ConditionType` (1 = P, 2 = PE, 3 = NA) y la API lo recibe y devuelve como `"P"`, `"PE"` o `"NA"`. Los informes guardados antes de este dato quedan sin él hasta que se editen.
- **Teléfonos:** se guardan en `dbo.SocialReportPhones`: código de área (tabla maestra *Códigos de área*) + número de 7 dígitos. Con "Agregar otro teléfono" caben hasta 4 del paciente, 2 del trabajo y 3 por cada familiar. En el PDF se escriben juntos: `0414-1234567 / 0212-8701234`.
- **Familiares o conocidos:** se guardan en `dbo.SocialReportContacts`: apellidos y nombres, parentesco (tabla maestra, con "Otros") y sus teléfonos (`SocialReportPhones.ContactId`). Con "Agregar otro familiar" caben hasta 3; un familiar sin ningún dato no se guarda. En la hoja 1 cada uno ocupa dos líneas, como en el papel: *Apellidos y Nombres* y *Teléfonos y Parentesco* (`0414-1234567 / 0212-8701234 (Hermana)`). Si no hay ninguno, se imprime un bloque en blanco. Cada teléfono de familiar guarda también una copia del parentesco en `SocialReportPhones.KinshipId`, que es donde estaba en la versión anterior.
- **Columnas en desuso:** siguen en `dbo.SocialReports`, sin uso (propiedades "sombra" en `SocialReportConfiguration`):
  - `Phone1`, `Phone2`, `WorkPhone`, `ContactPhone` y `ContactKinshipId`, de la primera versión. La migración `ReportPhones` copió su contenido a `SocialReportPhones`.
  - `BirthMunicipalityId`, `RaceId`, `HasIpasme`, `InsurancePolicy`, `ReferredBy`, `IsPediatric`, `GuardianFullName`, `GuardianIdentityCard`, `GuardianKinshipId` y `ClinicalDiagnosis`: municipio, raza, IPASME, póliza, referido por, paciente de pediatría con su representante y diagnóstico clínico salieron del formulario y del PDF. Los informes que ya los tenían los conservan; al editar no se tocan.
  - `ContactFullName`: el único familiar de la versión anterior. La migración `ReportContacts` lo copió a `SocialReportContacts` como familiar 1, con el parentesco de sus teléfonos (si sus teléfonos tenían parentescos distintos, se creó un familiar por parentesco).

  No se eliminaron porque borrar columnas con datos lo decide el usuario: si se quiere, se genera una migración que las elimine y se aplica a mano.

**Ayudas para llenarlo rápido**

- **Listas con búsqueda:** todas las listas se filtran escribiendo, sin importar acentos ni mayúsculas (`SearchableSelect`, en `components/ui`). Es la única lista desplegable del sistema: también la usan los formularios y filtros de las tablas maestras, usuarios, reportes y la paginación. Con menos de 8 opciones y sin "Otro" se abre sin caja de búsqueda.
- **Opción "Otros":** religión, estado civil, grado de instrucción, profesión u oficio, parentesco y código de área la tienen. Al elegirla se abre una ventana para escribir el valor; si en la búsqueda se escribe un valor que no está y se elige "Agregar «…»", se toma directo. La lista muestra el valor escrito ("Wicca (nuevo)"). Al guardar, el valor se agrega a la tabla maestra con sus mismas reglas: activo, sin duplicados (sin importar mayúsculas) y con la primera letra en mayúscula. Si ya existía, se reutiliza. Los códigos de área nuevos deben tener 4 dígitos y empezar por 0 (p. ej. `0261`).
- La fecha de ingreso es la de hoy por defecto.
- La edad se calcula sola con la fecha de nacimiento.
- Venezuela viene preseleccionada como país de nacimiento.
- La cédula toma su formato mientras se escribe (`V-12345678`).
- **Borrador:** se guarda en la pestaña (`sessionStorage`, por usuario). Si la sesión se cierra por inactividad a mitad de una entrevista, al volver se recupera. Se borra al guardar el informe o al descartarlo.
- **Campos que faltan:** si al guardar falta un campo obligatorio, se dice cuál y se lleva a la usuaria a su paso y al campo. El mensaje de error se quita en cuanto escribe o corrige el valor (también el del campo relacionado: la lista y su "Otros", la fila completa de un teléfono); ver `fieldsToRecheck` en `reportSteps.ts`.

**Historial de cambios**

Cada vez que se guarda un informe queda un registro en `dbo.SocialReportChanges`: fecha y hora, usuario (con su nombre tal como estaba ese día), si lo creó o guardó cambios, y qué campos cambió ("Apellidos, Teléfonos"). En *Editar*, el botón **Historial** lo muestra. La migración `ReportChanges` creó el registro de los informes que ya existían a partir de su fecha de creación y de su última edición; en esos no se sabe qué campos cambiaron.

**Regla de las 2 hojas**

- Cada campo tiene una longitud máxima (`Domain/Entities/Reports/SocialReportLimits.cs`, replicada en `frontend/src/features/reports-create/reportSchema.ts`). Los textos largos muestran un contador.
- El PDF (`Infrastructure/Reports/SocialReportPdfRenderer.cs`, con PDFsharp, licencia MIT) es de posición fija: las filas reparten toda la hoja y los renglones vacíos también se dibujan. Si un texto no cabe en su caja, la letra se achica (de 10 a 6,5 pt). Nunca se agrega una tercera hoja.
- La fuente Liberation Sans (SIL OFL 1.1) va incrustada en el ensamblado, así el PDF se ve igual en Windows y en Linux.
- Si cambia un límite, revise el PDF con todos los campos al máximo:

  ```bash
  REPORT_PDF_SAMPLES=/ruta/salida dotnet test --filter Write_samples_when_requested
  ```

**Membrete y nombre en los informes**

En *Configuración → Empresa y logo* se sube la imagen del encabezado oficial (banner del ministerio y logos; PNG o JPG). Se imprime a lo ancho, arriba de la hoja 1, seguida del **nombre en los informes** en mayúsculas ("INSTITUTO DE ONCOLOGÍA DR. LUIS RAZETTI") y el título "ENTREVISTA PRELIMINAR". Sin membrete, se usan el logo (si es PNG o JPG) y ese nombre.

El nombre en los informes (`CompanySettings.ReportInstitutionName`) es aparte del nombre de la empresa, que se muestra en el menú, el inicio de sesión y la pestaña del navegador ("Trabajo Social"). Si se deja vacío, el informe usa el nombre de la empresa. La migración `ReportInstitutionName` lo llenó con "Instituto de Oncología Dr. Luis Razetti"; en una base nueva lo pone `DbSeeder` (`Seed:ReportInstitutionName`).

**Quién ve qué**

La trabajadora tratante de un informe es la vinculada al usuario que lo crea. Si el usuario no tiene una vinculada, la elige en el último paso del formulario (sección 8) entre las trabajadoras sociales activas.

| Usuario | Puede |
|---|---|
| Trabajadora social | Crear informes, que firma ella. Ver, descargar y editar los que creó o en los que es la tratante. Al descargar no puede cambiar la firma. |
| Administrador | Ver, descargar y editar todos. Al ver el informe elige quién firma el PDF (por defecto, la trabajadora del informe). Si no tiene trabajadora vinculada, puede elegirla en el formulario o dejarla *Sin asignar*; sin elegir una, la firma sale en blanco para llenarla a mano. |
| Usuario sin trabajadora vinculada (no administrador) | Crear informes eligiendo la trabajadora tratante (obligatoria; la API responde con error en `socialWorkerId` si falta o está inactiva). Ver y editar los que creó, y cambiar la trabajadora al editar. |

- Para cualquier otro usuario, el informe "no existe": la API responde 404, no 403.
- Una trabajadora social con informes no se puede eliminar, porque los informes deben seguir mostrando quién los firmó. Puede inactivarse.

### Reportes: relación por vulnerabilidad

El menú *Reportes* (`REPORTS_GROUP`, sin ruta) se despliega en *Relación por vulnerabilidad* (`/reportes`, permiso `REPORTS`, el código que ya tenía el antiguo menú *Reportes*) y *Relación diaria Admisión* (`/reportes/relacion-diaria`, permiso `DAILY_CASES`). `DbSeeder` crea las opciones y da permiso de ver a los perfiles Administrador y Trabajadora Social. Las usuarias con la sesión abierta ven el menú nuevo al volver a iniciar sesión.

*Relación por vulnerabilidad* (antes "Admisiones por género y edad"; título del PDF y del Excel: "RELACIÓN POR VULNERABILIDAD"; archivo `Relacion-por-vulnerabilidad-aaaa-mm-dd-al-aaaa-mm-dd`) es la hoja de admisiones de Trabajo Social, armada sola con las entrevistas preliminares. Se elige el rango de **fecha de ingreso** (por defecto el mes actual; las flechas ‹ › pasan al mes completo anterior o siguiente). Puede tomar **como máximo dos meses**: la fecha final va en el mes de la inicial o en el siguiente (por ejemplo, del 16 de noviembre al 10 de diciembre, o noviembre y diciembre completos; del 20 de junio al 1 de agosto no). Al cambiar la fecha inicial, si la final queda antes o a más de dos meses, pasa al último día del mes de la inicial. Con dos meses, el encabezado dice "Noviembre – Diciembre 2026", cada día lleva su mes ("LUNES 30/11", "MARTES 01/12") y la semana que cruza de un mes al otro va entera; el PDF sigue en otra hoja si hace falta, sin cortar una semana. Se ve en pantalla y con los botones **Excel** y **PDF** se descarga.

El encabezado copia el de la hoja: el mes (o los dos meses) sobre "Fecha"; "Género" sobre Mujer F y Hombre M; MA, MAM, HA y HAM ocupando las dos filas; "Condición" sobre cada P, PE y NA; "Total" sobre Admisión.

**La pantalla** (`features/reports/ReportsPage.tsx`, diseño elegido en /design-shotgun):

- Con dos meses, *Admisiones del mes*, *Todo el mes* y *Condición del mes* pasan a decir *del período* / *Todo el período*, y los botones de semana llevan el mes (*Semana 3 · 30 nov–6 dic*).
- **Arriba:** *Admisiones del mes* (con una línea de las admisiones por día) y *Mujeres · Hombres* (con la barra y el porcentaje).
- **Semanas plegables:** cada semana es una tarjeta. Abierta muestra su parte de la hoja (días y TOTAL); cerrada, una línea con mujeres, hombres, PE y admisiones. Al entrar se abre la semana de hoy (o la primera). Los botones *Todo el mes* y *Semana N* abren todas o solo una. Al final va el **TOTAL GENERAL** (mujeres, hombres, P, PE, NA y admisiones).
- **Panel derecho:** el mes con flechas ‹ ›, *Desde* y *Hasta*, la trabajadora social (administrador), **Condición del mes** por género (una tarjeta para mujeres y otra para hombres, cada una con su total y P, PE y NA), los informes **por completar** y los botones **Descargar PDF** y **Descargar Excel**. En pantallas angostas el panel va primero.
- *Condición del mes* cuenta a todas las mujeres y todos los hombres, también a los menores de 18 (`WomenConditions` y `MenConditions` en la API). Por eso su P, PE y NA pueden ser mayores que la suma de las columnas de la hoja, que solo cuentan adultos y adultos mayores.

| Columna | Qué cuenta |
|---|---|
| Mujer F / Hombre M | Todas las mujeres / hombres ingresados ese día (sexo con código `F` o `M` en la tabla maestra *Sexo*). |
| MA / HA | Mujer / hombre adulto: de 18 a 54 años cumplidos a la fecha de ingreso. |
| MAM / HAM | Mujer / hombre adulto mayor: 55 años o más. |
| P, PE, NA | De cada grupo anterior, cuántos tienen pobreza, pobreza extrema o no aplica (tipo de condición del informe). |
| Admisión | Total de ingresos del día. |

- **Filas:** de lunes a jueves siempre, como la hoja; viernes, sábado y domingo solo si ese día hubo ingresos. Después de cada semana va su **TOTAL** y al final el **TOTAL GENERAL**.
- Los menores de 18 años cuentan en Mujer F u Hombre M y en Admisión, pero en ningún grupo de edad.
- Un informe sin sexo, fecha de nacimiento o tipo de condición (los anteriores a estos datos obligatorios) solo suma en Admisión. La pantalla los lista con un enlace para completarlos.
- **Quién ve qué:** cualquier usuario con permiso del reporte consulta **el suyo o el de cualquier trabajadora social** (no solo los que ve en *Consultar*). Por defecto se elige la trabajadora vinculada al usuario; *Todas* junta las de todas. En *Por completar*, el enlace *Completar* sale solo en los informes que el usuario puede editar (los suyos, o todos si es administrador).
- **API:** `GET /api/reports/admissions?from=&to=&socialWorkerId=` (JSON) y `GET /api/reports/admissions/{pdf|xlsx}` (archivo). Las edades y las reglas están en `Application/Reports/AdmissionReport.cs`.
- **Archivos:** el PDF es Carta horizontal (`Infrastructure/Reports/AdmissionReportRenderer.cs`, PDFsharp), con el membrete y el nombre en los informes. El mes cabe en una hoja: si hay muchos días con ingresos, las filas se achican; solo si ni así caben sigue en otra hoja con el encabezado repetido. El Excel usa ClosedXML (licencia MIT): una hoja con las mismas columnas, el encabezado fijo y lista para imprimir horizontal. `REPORT_PDF_SAMPLES=/ruta dotnet test --filter Write_samples_when_requested` también escribe `admisiones.pdf` y `admisiones.xlsx` de muestra.

### Reportes: relación diaria Admisión

*Reportes → Relación diaria Admisión* (antes "Relación diaria de casos"; archivo `Relacion-diaria-admision-aaaa-mm-dd`) reproduce la hoja diaria "Relación diaria de casos atendidos en servicio de admisión": una fila por cada entrevista preliminar con **fecha de ingreso** en el día elegido (por defecto hoy; flechas ‹ › para el día anterior o siguiente), en el orden en que se registraron. Se ve en pantalla y se descarga en **PDF** o **Excel**.

| Columna | De dónde sale |
|---|---|
| Historia clínica, Apellido y nombre | La entrevista. En pantalla, la historia lleva a *Editar* (si el usuario puede editar). |
| Edad | Años cumplidos a la fecha de ingreso, solo el número ("63"); en el Excel va como número. A un bebé de menos de un año se le deja la unidad ("8 meses"). |
| Localidad | El campo *Localidad* de la entrevista. |
| Adulto F / M | X si es mujer / hombre de 18 a 54 años cumplidos a la fecha de ingreso. |
| Adulto mayor F / M | X si es mujer / hombre de 55 años o más. Los menores de 18, o sin sexo o fecha de nacimiento, quedan sin X. |
| Graffar estrato | El tipo de condición de la entrevista, con su nombre: *Pobreza*, *Pobreza extrema* o *No aplica*. |
| Observación | **Vacía**, para escribir a mano: no es la observación de la entrevista preliminar. En el PDF cada fila tiene alto para tres renglones; en pantalla no se muestra. |

- **Encabezado como la hoja:** membrete (el de *Empresa y logo*), nombre en los informes, el título, *FECHA* a la izquierda y *TRABAJADORA SOCIAL* a la derecha ("Todas" si un administrador no filtra). "Adulto" y "Adulto mayor" van sobre sus F y M; las demás columnas ocupan las dos filas del encabezado. En la hoja en papel las dos columnas de edad dicen "ADULTO MAYOR"; aquí la primera es *Adulto* (18 a 54), con los mismos grupos que la relación por vulnerabilidad.
- **PDF en Carta vertical** (`Infrastructure/Reports/DailyCasesRenderer.cs`), para que quepan más pacientes por hoja: unas 21 filas con membrete y 23 sin él (cada fila tiene alto para tres renglones de observación). Cada hoja se completa con filas en blanco para anotar a mano; si los casos no caben, siguen en otra hoja con el encabezado repetido. Al pie van la leyenda, *Casos atendidos: N* y el número de página.
- **Excel:** una hoja con las mismas columnas, el encabezado fijo y lista para imprimir vertical.
- **Pantalla** (`features/reports/DailyCasesPage.tsx`): la tabla a la izquierda y, a la derecha, el día, la trabajadora social (administrador), el resumen del día (casos, mujeres, hombres, adultos, adultos mayores, P y PE) y las descargas. En pantallas angostas el panel va primero y la tabla se desplaza de lado.
- **Quién ve qué:** igual que la relación por vulnerabilidad: el suyo o el de cualquier trabajadora social (por defecto, la del usuario). La historia clínica lleva a *Editar* solo en los informes que el usuario puede editar.
- **API:** `GET /api/reports/daily-cases?date=&socialWorkerId=` (JSON) y `GET /api/reports/daily-cases/{pdf|xlsx}` (archivo). Las reglas están en `Application/Reports/DailyCasesReport.cs`. `REPORT_PDF_SAMPLES=/ruta dotnet test --filter Write_samples_when_requested` también escribe `relacion-diaria.pdf` y `relacion-diaria.xlsx` de muestra.

## Pruebas

```bash
cd backend && dotnet test     # 93 pruebas: auditoría, soft delete, unicidad, jerarquías, login, bloqueo, inactividad, revocación, datos precargados, usuarios, informes (filtros, historial y mayúsculas), PDF de 2 hojas, relación por vulnerabilidad y relación diaria
cd frontend && npm run build && npm run lint
```
