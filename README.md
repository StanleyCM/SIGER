# SIGER v1.0.0

**Sistema Integral de Gestión de Restaurante** para Superior Kitchen Essentials. Centraliza las reservaciones, los pedidos, la preparación en cocina y los cobros entre el sitio de clientes y la aplicación del personal.

[Repositorio de Stanley Camacho Abreu en GitHub](https://github.com/StanleyCM/SIGER)

## Funcionalidades

- **Clientes en la Web**. Consulta del menú por categoría, solicitud de reservaciones con verificación de disponibilidad y asignación de mesa, edición de reservaciones pendientes mediante el acceso de la reserva y creación de preórdenes con carrito.
- **Salón y cocina**. Gestión de mesas y reservaciones, recepción de clientes, activación de preórdenes, toma de pedidos y seguimiento de comandas hasta que estén listas.
- **Caja y administración**. Registro de cobros, historial de pagos, gestión de productos, categorías, promociones y usuarios, reportes de ventas y consulta de auditoría.

| Rol | Alcance |
| --- | --- |
| Administrador | Panel de operación, gestión de salón y reservaciones, órdenes, catálogo, personal, finanzas y auditoría. |
| Mesero | Mesas, reservaciones, toma de pedidos y seguimiento de órdenes. |
| Cocinero | Comandas de cocina y actualización de su estado de preparación. |
| Cajero | Cuentas por cobrar e historial de pagos. |
| Cliente | La API restringe su acceso autenticado a sus propias reservaciones. El sitio Web permite reservar como invitado. |

## Arquitectura y repositorio

SIGER.Web y SIGER.Desktop consumen la API REST. Application contiene los casos de uso y depende de Domain. Infrastructure implementa los contratos de Application y la API integra ambas capas. Supabase proporciona PostgreSQL, autenticación y almacenamiento de imágenes del menú.

| Ruta | Responsabilidad y tecnologías |
| --- | --- |
| [SIGER.Domain](SIGER.Domain/) | Entidades, estados y reglas del dominio en C#. |
| [SIGER.Application](SIGER.Application/) | Casos de uso, servicios, contratos y DTO. |
| [SIGER.Infrastructure](SIGER.Infrastructure/) | Persistencia con Entity Framework Core y Npgsql e integración con Supabase Auth. |
| [SIGER.API](SIGER.API/) | ASP.NET Core 10, API REST, autorización por roles, validación JWT y OpenAPI en desarrollo. |
| [SIGER.Desktop](SIGER.Desktop/) | Cliente nativo Windows Forms sobre .NET 10. |
| [siger.web](siger.web/) | Sitio público con React 19 y Vite 8. Pruebas con Vitest y Testing Library. |
| [SIGER.Tests](SIGER.Tests/) | Pruebas xUnit de aplicación, API, infraestructura y servicios de Desktop. |
| [scripts](scripts/) | Arranque de Compose, generación del instalador, diagnóstico y scripts SQL. |
| [SIGER.slnx](SIGER.slnx) y [compose.yaml](compose.yaml) | Solución de Visual Studio y configuración local de API y Web en contenedores. |

## Requisitos

- Windows x64 en una edición de Windows 10 u 11 compatible con .NET 10. El instalador autocontenido incluye el runtime. [Versiones de Windows compatibles](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions)
- Para desarrollar o compilar, SDK de .NET 10, Node.js 24 con npm y PowerShell 7.2 o posterior para los scripts. Para usar el IDE, Visual Studio 2026 con las cargas **Desarrollo de escritorio de .NET** y **ASP.NET y desarrollo web**. El SDK 10.0.4xx corresponde a Visual Studio 18.9 o posterior. [Compatibilidad de Visual Studio y el SDK](https://learn.microsoft.com/en-us/dotnet/core/porting/versioning-sdk-msbuild-vs)
- Docker Desktop con contenedores Linux y Docker Compose para la ejecución en contenedores. NSIS 3.13 para generar el instalador.
- Un proyecto Supabase con el esquema base de SIGER y, para acceder a Desktop, una cuenta de Supabase Auth vinculada a un perfil activo de personal.

## Configuración de Supabase

1. Obtén la URL HTTPS del proyecto, la cadena de PostgreSQL y la clave de servidor *service role*. Descarga la CA oficial de la base desde la configuración de SSL del proyecto. Usa el nombre de servidor provisto por Supabase para comprobar la identidad con `SSL Mode=VerifyFull` y apunta `Root Certificate` a la CA. [Conexión a PostgreSQL](https://supabase.com/docs/guides/database/connecting-to-postgres)
2. Supabase Auth debe emitir JWT firmados con `ES256` o `RS256`. SIGER.API valida la firma con las claves públicas JWKS del proyecto. [Claves de firma de Supabase](https://supabase.com/docs/guides/auth/signing-keys)
3. Desde la raíz, ejecuta la configuración interactiva. Guarda `ConnectionStrings:SIGERDatabase`, `Supabase:Url` y `Supabase:ServiceRoleKey` en los **User Secrets** locales de SIGER.API. Reutiliza esos valores para Compose y prepara el certificado HTTPS de desarrollo para `localhost`.

```powershell
pwsh -File .\scripts\Invoke-SigerCompose.ps1 -Action Initialize
```

Introduce los valores cuando el script los solicite. Conserva las claves y certificados privados fuera de Git y de las variables `VITE_*`.

Fuera de Development, la API admite `ConnectionStrings__SIGERDatabase`, `Supabase__Url` y `Supabase__ServiceRoleKey` como variables de entorno. Si la Web y la API tienen orígenes distintos, define en la API orígenes HTTPS explícitos mediante `Cors__AllowedOrigins__0` y los índices siguientes.

El script [003_guest_reservations_preorders.sql](scripts/database/003_guest_reservations_preorders.sql) complementa el esquema existente con los cambios de reservaciones y preórdenes. El script [004_reporting_query_indexes.sql](scripts/database/004_reporting_query_indexes.sql) contiene dos índices de aplicación manual. La API y Compose no ejecutan esos scripts al arrancar.

## Ejecución desde Visual Studio

1. Abre **SIGER.slnx**, selecciona **SIGER.API** como proyecto de inicio y el perfil **http**. Ejecuta la API en `http://localhost:5179`.
2. Con la API en ejecución, en el Explorador de soluciones, usa **Depurar → Iniciar nueva instancia** sobre **SIGER.Desktop**. Desktop utiliza esa URL por defecto. Si ya configuraste `SIGER_API_BASE_URL`, comprueba que apunte a la API que vas a usar. [Depuración de varios proyectos](https://learn.microsoft.com/en-us/visualstudio/debugger/debug-multiple-processes)
3. Inicia la Web en otra terminal con los comandos indicados abajo.

También puedes iniciar la API con el mismo perfil desde la raíz. Swagger está disponible en `http://localhost:5179/swagger/index.html` en Development.

```powershell
dotnet run --project SIGER.API --launch-profile http
```

Desde `siger.web`, instala las dependencias y arranca Vite. La Web se abre en `http://localhost:49338`, origen autorizado por la API en desarrollo. Puedes cambiar la URL de la API con `VITE_API_BASE_URL` en `.env.development.local`.

```powershell
npm.cmd ci
npm.cmd run dev
```

## Ejecución mediante Docker Compose

Una vez ejecutado `Initialize` y con Docker Desktop iniciado, usa estos comandos desde la raíz.

```powershell
pwsh -File .\scripts\Invoke-SigerCompose.ps1 -Action Start
pwsh -File .\scripts\Invoke-SigerCompose.ps1 -Action Status
pwsh -File .\scripts\Invoke-SigerCompose.ps1 -Action Stop
```

Abre **https://localhost:8443** mientras Compose esté en ejecución. Nginx sirve la Web y reenvía `/api/` a `api:8080` dentro de Docker. Desde Windows, Desktop utiliza la misma URL HTTPS que el navegador. Supabase sigue siendo externo a Compose y la API verifica su certificado.

## Instalación de SIGER.Desktop

Ejecuta `SIGER.Desktop-1.0.0-win-x64-Setup.exe` y selecciona conservar la URL configurada, usar la API nativa o conectarte a Compose. Encontrarás **SIGER Desktop** en Inicio. Puedes quitarlo desde **Configuración → Aplicaciones instaladas**. La desinstalación conserva `SIGER_API_BASE_URL`.

Para generar el instalador localmente con NSIS, ejecuta desde la raíz. Si usas la edición portátil, indica la ruta a `makensis.exe` con `-MakensisPath`. El script deja el instalador en Descargas por defecto e imprime su SHA-256.

```powershell
pwsh -File .\scripts\Build-SigerDesktopInstaller.ps1
```

## Compilación y pruebas

Desde la raíz, compila Release y ejecuta las pruebas .NET. Para incluir las pruebas de integración, usa un **servidor PostgreSQL local desechable** con permiso para crear bases. El conjunto crea y elimina sus propias bases de prueba. Si omites `SIGER_TEST_POSTGRES`, se saltan las 19 pruebas que requieren PostgreSQL.

```powershell
dotnet build SIGER.slnx -c Release
$env:SIGER_TEST_POSTGRES = Read-Host 'Cadena Npgsql del PostgreSQL local desechable' -MaskInput
dotnet test SIGER.Tests/SIGER.Tests.csproj -c Release --no-build
```

Desde otra terminal, en `siger.web`, ejecuta lo siguiente con las dependencias instaladas. `https://api.siger.test` sirve para verificar el build localmente. Para un build destinado a otro entorno, indica la URL HTTPS real de la API sin `/api/v1`. Vite rechaza las direcciones de loopback en este modo. Compose usa su propio build de mismo origen.

```powershell
npm.cmd run test -- --maxWorkers=1
npm.cmd run lint
$env:VITE_API_BASE_URL = 'https://api.siger.test'
npm.cmd run build
```

## Últimas validaciones

Verificación de v1.0.0 del **2 de diciembre de 2026**.

| Comprobación | Resultado |
| --- | --- |
| Compilación Release | Correcta, sin advertencias ni errores. |
| Pruebas .NET | 213/213, incluidas 19 con PostgreSQL desechable. |
| Web | 31/31 con un trabajador. ESLint y build de producción correctos. |
| Desarrollo local | Vite, API y Swagger respondieron con HTTP 200. CORS autorizó el origen local de Vite. |
| Docker Compose | API y Web saludables. El sitio respondió con HTTP 200 y el catálogo devolvió 6 categorías y 30 productos. |
| SIGER.Desktop | Instalación, acceso directo y desinstalación verificados. Inicio de sesión y navegación comprobados desde los archivos instalados contra la API Docker aislada. Catálogo consultado desde la API nativa y Compose. |

## Limitaciones conocidas

- Compose publica el servicio solo en la interfaz local. No hay despliegue público ni dominio de producción configurado.
- El repositorio requiere un esquema base de SIGER existente. Los scripts SQL versionados son complementarios y los dos índices quedan para una aplicación manual.
- Las preórdenes Web se vinculan a la reservación. El personal las activa y el cobro se registra en caja. El sitio no procesa pagos en línea.
- El instalador no está firmado. Quedan pendientes el arranque directo en un Windows limpio, la revisión visual al 125 % y 150 % de DPI y el arranque completo desde Visual Studio. El perfil HTTP de la API se verificó desde terminal.
