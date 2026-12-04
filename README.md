<div align="center">

<img src="docs/capturas/siger-icon.png" alt="Icono oficial de SIGER" width="88">

# SIGER | Superior Kitchen Essentials

**Sistema Integral de Gestión de Restaurante**

Reservas y preórdenes para el cliente. Mesas, cocina y cobros para el equipo. Una API conecta todo el servicio.

[**Descargar para Windows x64**](https://github.com/StanleyCM/SIGER/releases/download/v1.0.0/SIGER.Desktop-1.0.0-win-x64-Setup.exe) · [Ver v1.0.0](https://github.com/StanleyCM/SIGER/releases/tag/v1.0.0) · [Guía técnica](docs/desarrollo.md)

</div>

## Descripción del proyecto

**SIGER** es un proyecto académico de gestión de restaurantes desarrollado para **Superior Kitchen Essentials**. Su objetivo es que una reserva hecha por internet llegue al equipo de salón y pueda seguirse hasta el cobro, sin llevar registros separados para la web, el mesero, la cocina y la caja.

La solución tiene tres componentes: **SIGER.Desktop**, la aplicación de Windows para el personal; **SIGER.Web**, el sitio para los clientes; y **SIGER.API**, que concentra las reglas de negocio y el acceso a los datos.

## El sistema en pantalla

### SIGER.Desktop · El restaurante por dentro

El panel de administración reúne indicadores de mesas, cocina, reservaciones y ventas. El menú lateral cambia según el rol del empleado.

<p align="center">
  <a href="docs/capturas/escritorio-panel.png"><img src="docs/capturas/escritorio-panel.png" alt="Panel real de SIGER.Desktop: menú lateral e indicadores operativos" width="100%"></a>
</p>

*Panel de SIGER.Desktop en funcionamiento. Recorte de la demostración del 1 de diciembre, previa al cierre de v1.0.0.*

#### Mesero · Salón

Consulta qué mesas están disponibles u ocupadas y abre una orden desde la mesa.

[![Vista del mesero con las mesas y su estado](docs/capturas/desktop-mesero.png)](docs/capturas/desktop-mesero.png)

#### Cocinero · Comandas

Revisa los pedidos pendientes, inicia su preparación y márcalos como listos para servir.

[![Cola de cocina con comandas pendientes, en preparación y listas](docs/capturas/desktop-cocina.png)](docs/capturas/desktop-cocina.png)

#### Cajero · Cobros

Consulta el detalle de la cuenta, elige el método de pago y registra el cobro.

[![Pantalla de caja con el detalle de una cuenta y los métodos de pago](docs/capturas/desktop-cajero.png)](docs/capturas/desktop-cajero.png)

### SIGER.Web · La experiencia del cliente

El cliente puede consultar el menú y recorrer el proceso de reserva sin crear una cuenta. La preorden es opcional y el pago se registra en caja.

| Inicio | Reservar mesa |
| :---: | :---: |
| [![Portada pública de Superior Kitchen Essentials](docs/capturas/web-inicio.webp)](docs/capturas/web-inicio.webp) | [![Formulario de reservación de SIGER.Web](docs/capturas/web-reservas.webp)](docs/capturas/web-reservas.webp) |

*Capturas de SIGER.Web ejecutado desde la rama principal. Haz clic en cada imagen para ampliarla.*

**Menú por categorías.** El cliente puede explorar los platos y ver sus precios antes de reservar.

[![Menú de SIGER.Web con filtros por categoría, fotos y precios](docs/capturas/web-menu.png)](docs/capturas/web-menu.png)

**Preorden opcional.** Tras solicitar la reserva, el cliente puede añadir platos al carrito y revisar el resumen al guardarlo. La reserva sigue pendiente hasta que el restaurante la confirme.

| Elegir platos | Preorden registrada |
| :---: | :---: |
| [![Selección de platos y carrito de preorden](docs/capturas/web-preorden.png)](docs/capturas/web-preorden.png) | [![Reserva recibida y resumen de la preorden registrada](docs/capturas/web-preorden-registrada.png)](docs/capturas/web-preorden-registrada.png) |

## Características principales

| Perfil | Funciones |
| --- | --- |
| **Cliente · Web** | Consulta el menú por categoría, verifica horarios, solicita una mesa, consulta o edita una reserva pendiente con su acceso y añade una preorden. |
| **Mesero · Windows** | Gestiona mesas y reservaciones, registra llegadas, activa preórdenes y toma pedidos. |
| **Cocina · Windows** | Consulta las comandas y marca el avance de cada pedido hasta que esté listo para servir. |
| **Cajero · Windows** | Consulta cuentas pendientes, registra el cobro y revisa el historial de pagos. |
| **Administrador · Windows** | Supervisa la operación y administra catálogo, promociones y personal. Consulta reportes de ventas y auditoría. |

### Ejemplo: una reserva con preorden

1. **El cliente** elige fecha, horario y cantidad de personas. Tras reservar, agrega platos a su preorden.
2. **El mesero** registra su llegada y activa la preorden para enviarla a cocina.
3. **Cocina** recibe la comanda y actualiza su estado durante la preparación.
4. **Caja** registra el pago. El cobro no se realiza en la web.

## Arquitectura

```mermaid
flowchart LR
    W["SIGER.Web · Clientes"] -->|HTTP| A["SIGER.API"]
    D["SIGER.Desktop · Personal"] -->|HTTP| A
    A --> U["Application · Casos de uso"]
    U --> R["Domain · Reglas y entidades"]
    A --> I["Infrastructure · Persistencia e identidad"]
    I --> P["Supabase · PostgreSQL y Auth"]
```

La web y la app de Windows consultan la API; ninguna se conecta directamente a PostgreSQL. La API valida la identidad y el rol antes de ejecutar las operaciones del personal.

| Parte del proyecto | Responsabilidad y tecnología |
| --- | --- |
| [SIGER.Desktop](SIGER.Desktop/) | Aplicación nativa de Windows con Windows Forms y .NET 10. |
| [SIGER.Web](siger.web/) | Portal público con React 19 y Vite. |
| [SIGER.API](SIGER.API/) | API REST con ASP.NET Core, JWT y Swagger en desarrollo. |
| [Domain](SIGER.Domain/) y [Application](SIGER.Application/) | Entidades, reglas de negocio y casos de uso. |
| [Infrastructure](SIGER.Infrastructure/) | Acceso a PostgreSQL mediante EF Core y Npgsql, e integración con Supabase Auth. |
| [Pruebas .NET](SIGER.Tests/) y [pruebas web](siger.web/src/test/) | xUnit y Vitest para verificar reglas, API y comportamiento de las interfaces. |

## Resultados y validación

La [versión v1.0.0](https://github.com/StanleyCM/SIGER/releases/tag/v1.0.0) se publicó con **213 pruebas .NET y 31 pruebas web aprobadas**, compilación Release correcta y verificación del catálogo con Docker Compose. Esos resultados corresponden al cierre de la versión; los pasos para reproducirlos están en la [guía técnica](docs/desarrollo.md#compilación-y-pruebas).

## Cómo probar SIGER

| Si quieres… | Empieza aquí |
| --- | --- |
| **Usar la app en Windows** | Descarga el [instalador x64](https://github.com/StanleyCM/SIGER/releases/download/v1.0.0/SIGER.Desktop-1.0.0-win-x64-Setup.exe). Incluye .NET, pero no la API ni una cuenta. Necesitas una instancia de SIGER.API activa y acceso como personal. El instalador no tiene firma digital; puedes verificar su [SHA-256](https://github.com/StanleyCM/SIGER/releases/download/v1.0.0/SHA256SUMS.txt). |
| **Levantar la web y la API** | Sigue la [guía de Docker Compose](docs/desarrollo.md#ejecución-mediante-docker-compose) o el [arranque con Visual Studio y Vite](docs/desarrollo.md#ejecución-desde-visual-studio). |
| **Revisar el código o las pruebas** | Abre [SIGER.slnx](SIGER.slnx) y consulta la [guía técnica](docs/desarrollo.md) para configuración, compilación y pruebas. |

**Alcance de la versión:** no se incluye una demo pública. Para levantar el flujo completo necesitas un proyecto Supabase con el esquema base de SIGER. Los scripts versionados complementan ese esquema; no crean la base completa desde cero.

**Autor:** [Stanley Camacho Abreu](https://github.com/StanleyCM)
