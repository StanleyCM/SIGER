# SIGER

**Sistema Integral de Gestión de Restaurante para Superior Kitchen Essentials**

SIGER conecta las reservaciones de los clientes con la operación del restaurante. Desde la web, el cliente consulta el menú, reserva una mesa y puede elegir qué pedir antes de llegar. Desde Windows, el personal recibe la reserva, gestiona el pedido en salón y cocina, y registra el cobro en caja.

[**Descargar para Windows x64**](https://github.com/StanleyCM/SIGER/releases/download/v1.0.0/SIGER.Desktop-1.0.0-win-x64-Setup.exe) · [Versión v1.0.0](https://github.com/StanleyCM/SIGER/releases/tag/v1.0.0) · [Guía técnica](docs/desarrollo.md)

![Inicio de Superior Kitchen Essentials en SIGER.Web](docs/capturas/web-inicio.webp)

## Qué puedes hacer con SIGER

| Quién | Dónde | Qué puede hacer |
| --- | --- | --- |
| Cliente | Web | Consultar el menú por categoría, comprobar horarios disponibles, reservar sin cuenta, consultar o editar una reserva pendiente con su acceso y añadir una preorden. |
| Mesero | Windows | Gestionar mesas y reservas, registrar la llegada, activar preórdenes y tomar pedidos. |
| Cocina | Windows | Consultar las comandas y actualizar su estado hasta que estén listas para servir. |
| Cajero | Windows | Consultar cuentas pendientes, registrar cobros y revisar el historial de pagos. |
| Administrador | Windows | Gestionar productos, categorías, promociones y personal, y revisar reportes de ventas y auditoría. |

**Ejemplo:** el cliente reserva y añade una preorden. Al llegar, el mesero activa la preorden, cocina prepara la comanda y caja registra el cobro. La web no procesa pagos en línea.

## Capturas de la web

**Reservar una mesa.** El cliente indica cuántas personas van, elige una fecha y consulta los horarios antes de enviar la solicitud.

![Formulario de reservación de SIGER.Web con campos de contacto, fecha y horarios](docs/capturas/web-reservas.webp)

*Capturas tomadas del código de SIGER.Web en [esta revisión de la rama principal](https://github.com/StanleyCM/SIGER/tree/0a314fa6a1c4a8725823f11050ce96663e012abd), sin datos de clientes.*

## Cómo probarlo

### Instalar la aplicación de Windows

1. Descarga el [instalador x64](https://github.com/StanleyCM/SIGER/releases/download/v1.0.0/SIGER.Desktop-1.0.0-win-x64-Setup.exe). Incluye el entorno de .NET y no tiene firma digital. Puedes comparar el archivo con el [SHA-256 publicado](https://github.com/StanleyCM/SIGER/releases/download/v1.0.0/SHA256SUMS.txt).
2. Durante la instalación, conserva la URL de una API ya configurada o selecciona la opción que corresponda a tu entorno local: API nativa o Docker Compose.
3. Abre **SIGER Desktop** desde Inicio e inicia sesión con una cuenta de personal. Las pantallas disponibles dependen de tu rol.

**Antes de instalar:** el instalador solo incluye la aplicación de Windows. Para iniciar sesión y trabajar necesitas una instancia de SIGER.API en ejecución y una cuenta activa con rol de personal.

### Levantar la web y la API

El repositorio no ofrece una demo pública. Para probar el flujo completo en tu equipo, necesitas un proyecto Supabase con el esquema base de SIGER ya configurado. Los scripts SQL del repositorio complementan ese esquema; no lo crean desde cero.

- **Con Docker Compose:** sigue la [configuración de Supabase](docs/desarrollo.md#configuración-de-supabase) y el [arranque con Compose](docs/desarrollo.md#ejecución-mediante-docker-compose). Con la aplicación en ejecución, abre `https://localhost:8443` con la configuración predeterminada.
- **Desde Visual Studio y Vite:** sigue la [guía de ejecución local](docs/desarrollo.md#ejecución-desde-visual-studio). Por defecto, la API escucha en `http://localhost:5179` y la web en `http://localhost:49338`.

## Cómo está construido

| Componente | Tecnología y función |
| --- | --- |
| [SIGER.Web](siger.web/) | React y Vite. Sitio público para el menú, las reservas y las preórdenes. |
| [SIGER.Desktop](SIGER.Desktop/) | Windows Forms sobre .NET 10. Operación del restaurante según el rol. |
| [SIGER.API](SIGER.API/) | ASP.NET Core. API compartida para ambas aplicaciones. |
| Datos y autenticación | PostgreSQL y Supabase Auth, con Entity Framework Core y Npgsql para la persistencia. |

En la [guía técnica](docs/desarrollo.md) están la arquitectura por capas, la configuración, los comandos de compilación, las pruebas y la generación del instalador. Para los resultados de validación de v1.0.0, consulta las [notas de la versión](https://github.com/StanleyCM/SIGER/releases/tag/v1.0.0).

**Autor:** [Stanley Camacho Abreu](https://github.com/StanleyCM)
