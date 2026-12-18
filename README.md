# ERP Repuestos

ERP de escritorio para comercios de repuestos: ventas, facturación electrónica (ARCA), stock, cuentas corrientes, compras, caja y bancos.

- **Cliente:** C# + Avalonia (Windows y macOS).
- **Servidor:** API ASP.NET Core en un servidor local.
- **Base de datos:** PostgreSQL + Entity Framework Core.

El desarrollo va por fases (0 Base, 1 Maestros, 2 Ventas, 3 Fiscal, 4 Compras, 5 Caja y bancos, 6 Web). Cada cambio entra por pull request.

## Estructura

| Carpeta | Qué tiene |
| --- | --- |
| `src/ErpRepuestos.Domain` | Entidades y reglas de negocio. No conoce la base ni la UI. |
| `src/ErpRepuestos.Infrastructure` | EF Core, migraciones, auditoría, usuarios y roles (Identity). |
| `src/ErpRepuestos.Api` | API que corre en el servidor del local. |
| `src/ErpRepuestos.Client` | Aplicación de escritorio (Avalonia, patrón MVVM). |
| `tests/ErpRepuestos.Tests` | Pruebas (xUnit) contra un PostgreSQL real. |

## Reglas que ya aplica la base

- **Nada se borra:** las entidades se dan de baja con `DarDeBaja()`. Un borrado físico tira error.
- **Auditoría automática:** cada alta, modificación o baja deja un registro con usuario, fecha y valores antes/después (tabla `auditoria`).
- **Roles con permisos:** Administrador, Vendedor y Consulta (solo ve totales e informes). Los permisos están en `Domain/Seguridad/Permisos.cs`.
- **Ingreso con usuario y clave:** la API entrega un token que dura 12 horas. Después de 5 intentos fallidos el usuario queda bloqueado 15 minutos.
- **Claves configurables:** por defecto alcanza con un PIN de 4 caracteres (ej. `1045`). Las reglas (largo mínimo, mayúsculas, números, símbolos, intentos y minutos de bloqueo) se cambian en `appsettings.json`, sección `Erp:Claves`.
- **Administración de usuarios** (`/usuarios`, permiso `configuracion.usuarios`): alta, edición de nombre/rol/tope de descuento, baja y reactivación, reseteo de clave (queda obligado a cambiarla) y desbloqueo. Nunca puede quedar el sistema sin un administrador activo. Los ingresos, bloqueos y cambios de clave quedan en la auditoría.
- **Cambio de clave obligatorio:** el usuario `admin` inicial (y cualquiera con la clave reseteada) solo puede cambiar la clave hasta que la cambie.
- **Menú según permisos:** el cliente solo muestra los menús que el rol permite, y la API lo vuelve a validar.
- **Nombres en la base en snake_case** (`depositos`, `creado_en`), para que sea cómodo consultar con SQL.

## Cómo correrlo en tu máquina

1. Instalar el [SDK de .NET 10](https://dotnet.microsoft.com/download) y [PostgreSQL 16](https://www.postgresql.org/download/).
2. Crear el usuario y la base de desarrollo:
   ```sql
   CREATE ROLE erp LOGIN PASSWORD 'erp' CREATEDB;
   CREATE DATABASE erp OWNER erp;
   ```
3. Levantar la API (crea las tablas, los roles, el depósito central y el usuario `admin` al arrancar):
   ```
   dotnet run --project src/ErpRepuestos.Api
   ```
   Probar en el navegador: http://localhost:5080/salud tiene que decir `Healthy`.
4. Abrir el cliente e ingresar con `admin` / `Admin1234` (en desarrollo). Te va a pedir una clave nueva (puede ser un PIN de 4 números):
   ```
   dotnet run --project src/ErpRepuestos.Client
   ```
   Si la API está en otra máquina, crear `erp.config.json` junto al ejecutable con `{ "ApiUrl": "http://servidor:5080" }`.
5. Correr las pruebas (necesitan el usuario `erp` del paso 2):
   ```
   dotnet test
   ```

## Instalación en el servidor del local

En producción no hay clave por defecto: la primera vez hay que indicar la clave inicial del `admin`, por ejemplo con la variable de entorno `Erp__ClaveAdministradorInicial`. Solo se usa si todavía no existe ningún usuario.

## Cambios en la base de datos

Después de modificar una entidad o su configuración, generar la migración:

```
dotnet tool restore
dotnet ef migrations add NombreDelCambio -p src/ErpRepuestos.Infrastructure -s src/ErpRepuestos.Infrastructure -o Persistencia/Migraciones
```

La CI falla si un cambio de modelo no tiene su migración.
