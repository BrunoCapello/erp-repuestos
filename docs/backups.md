# Backups

El servidor copia toda la base una vez por día, cifrada con AES-256. Se configura en **Configuración > Empresa > Backups**.

- **Carpeta**: en la PC donde corre el servidor. **Segunda carpeta**: otro lugar (un pendrive, OneDrive), por si se rompe esa PC.
- **Hora**: si la PC está apagada a esa hora, el backup se hace al arrancar el servidor. Si falla, prueba de nuevo a la hora.
- **Clave**: no se guarda en ningún lado. **Anotala fuera de la PC: sin ella el backup no se puede abrir.**
- Los más viejos que los días elegidos se borran solos, después de hacer uno nuevo.
- Si no hay backup, el último falló o tiene 2 días o más, aparece una tarjeta en Inicio.

Usa `pg_dump`. Con la base en Docker toma el del contenedor (Docker tiene que estar disponible para el usuario que corre la API); si no,
el de PostgreSQL instalado en la PC.

## Restaurar

Se carga siempre en una base **nueva**: nunca pisa una que tenga datos.

```powershell
dotnet run --project src/ErpRepuestos.Importador -- `
  --restaurar "C:\Backups\erp-2026-01-31-130000.erpbak" `
  --erp "Host=localhost;Port=5433;Database=erp_restaurada;Username=erp;Password=erp"
```

Pide la clave y crea la base `erp_restaurada`. Para usarla, arrancá la API con ese nombre en `ConnectionStrings__Erp` (`Database=erp_restaurada`).
Conviene probar una restauración cada tanto: un backup que nunca se probó no es seguro que sirva.
