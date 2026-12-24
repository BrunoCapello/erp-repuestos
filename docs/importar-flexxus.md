# Importar los datos de Flexxus

El importador (`src/ErpRepuestos.Importador`) lee la base de Flexxus y carga en el ERP:
rubros, marcas, artículos (código, descripción, costo en pesos o dólares, margen público y mayorista de cada artículo,
activo, permite stock negativo y stock mínimo), el stock actual en el depósito central y la cotización del dólar.
También los clientes y los proveedores (más abajo está el detalle).

Solo **lee** Flexxus: no le cambia nada. Se puede correr las veces que haga falta: la segunda vez actualiza lo que haya
cambiado en Flexxus y no duplica nada.

Todos los comandos van en PowerShell, desde la carpeta del repo. Qué hacer según lo que necesites:

| Quiero traer | Sección |
| --- | --- |
| Artículos, clientes, proveedores y stock | [Simular](#2-simular) y [Grabar](#3-grabar) |
| Solo bancos y sucursales | [Bancos y sucursales](#bancos-y-sucursales) |
| Solo las fotos de los artículos | [Fotos de los artículos](#fotos-de-los-artículos) |

Antes, siempre: tener abierto Docker Desktop, haber arrancado la API al menos una vez con la última versión (es la que
actualiza la base) y tener levantado el Firebird del punto 1 (`docker start flexxus-fb` si ya lo habías creado).

## 1. Preparar Flexxus (una sola vez)

La base de Flexxus es Firebird 2.5 (archivo `.gdb`). Se levanta un Firebird 2.5 en Docker, apuntando a una **copia**
del backup (nunca al archivo que está usando Flexxus):

```powershell
mkdir C:\flexxus-copia
copy "D:\ruta\del\backup\DB-GBCMOTOS.gdb" C:\flexxus-copia\
docker run -d --name flexxus-fb -p 3051:3050 -e ISC_PASSWORD=masterkey -v C:\flexxus-copia:/firebird/data jacobalberty/firebird:2.5.9-ss
```

## 2. Simular

La base del ERP ya tiene que existir (la crea la API la primera vez que arranca). Sin `--aplicar` solo muestra
qué haría:

```powershell
dotnet run --project src/ErpRepuestos.Importador -- `
  --flexxus "DataSource=localhost;Port=3051;Database=/firebird/data/DB-GBCMOTOS.gdb;User=SYSDBA;Password=masterkey;Charset=WIN1252" `
  --erp "Host=localhost;Port=5433;Database=erp;Username=erp;Password=erp"
```

El informe dice cuántos artículos son nuevos, cuáles cambian, cuántos ajustes de stock hace y los avisos.

## 3. Grabar

El mismo comando con `--aplicar` al final. Todo entra en una sola transacción: si algo falla, no queda nada a medias.

## Reglas

- El código del ERP es el **código particular** de Flexxus (el que se ve en las pantallas, ej. 2832).
- El código se copia tal cual, con los ceros adelante: `09940` y `9940` son dos artículos distintos y cada uno se
  busca por su código.
- Proveedores de cada artículo: se traen los vigentes, con el código que le da cada uno, su precio y desde cuándo vale (un precio más nuevo cargado en el ERP no se pisa), más los que aparecen en alguna factura
  de compra. El último ingreso sale de esas facturas; con `--flexxus-compras "<conexión a DB-MLT-...gdb>"` cuenta también las de la
  segunda base. La posición arancelaria está vacía en Flexxus: se carga a mano en la ficha.
- Listas: la 1 de Flexxus es la pública, la 2 la de mecánicos y la 3 la mayorista.
- Cada artículo conserva su margen de Flexxus (listas 1, 2 y 3) como margen propio, así los precios no cambian. Con `--tramos`
  no se copian y mandan los tramos de la tabla de precios.
- El stock queda igual al de Flexxus, con un movimiento "Saldo inicial" por artículo (se ve en Ajustes de stock).
- La cotización del dólar se carga solo si el ERP todavía no tiene ninguna.
- La ubicación (subdepósito, ej. `10D`) pasa a la ficha del artículo, solapa Stock.
- IVA: Flexxus no lo tiene cargado por artículo, así que todos entran con 21 %.

## Clientes

- Se importan junto con los artículos, buscándolos por código tal cual (`0944` y `944` son distintos).
- Lista 1 de Flexxus → pública, lista 2 → mecánicos, listas 3 y 4 → mayorista.
- Condición de IVA: RI, MO, EX y CF. El CUIT se guarda sin guiones; si no es válido queda vacío y sale un aviso.
- La bonificación de Flexxus pasa como descuento. Cuenta corriente y límite de crédito se copian (límite 0 = sin límite).

## Proveedores

- Se importan junto con los clientes y con las mismas reglas: código tal cual (`00121`), CUIT validado, límite 0 = sin límite.
- Días de vencimiento 0 en Flexxus queda vacío: se usa el plazo general.

## Bancos, sucursales y cuentas propias

- Van con la importación completa. Para agregar solo eso, sin tocar artículos, clientes ni stock, poné `--solo-bancos`
  (primero sin `--aplicar`, para ver cuántos son):

```powershell
dotnet run --project src/ErpRepuestos.Importador -- --solo-bancos `
  --flexxus "DataSource=localhost;Port=3051;Database=/firebird/data/DB-GBCMOTOS.gdb;User=SYSDBA;Password=masterkey;Charset=WIN1252" `
  --erp "Host=localhost;Port=5433;Database=erp;Username=erp;Password=erp"
```

- El banco se reconoce por su número (las 3 primeras cifras del cheque) y la sucursal por el suyo dentro del banco. Lo que ya
  está cargado en el ERP no se cambia.
- También vienen las cuentas propias activas (las de "Cuentas bancarias"). Sin ellas, en una transferencia no se completa nada al
  escribir "merc" o "gal". Se reconocen por el número de cuenta: si se corre dos veces, no se repiten.
- Los cheques en cartera vienen con los saldos (punto siguiente).

## Saldos de cuentas corrientes y cheques en cartera

Trae cada comprobante con algo sin saldar, de clientes y de proveedores, y los cheques de terceros que siguen en cartera.
Necesita los clientes y proveedores ya importados. Con `--flexxus-compras` (la base `DB-MLT-...gdb`) vienen también los del modo negro.

```powershell
dotnet run --project src/ErpRepuestos.Importador -- --solo-saldos `
  --flexxus "DataSource=localhost;Port=3051;Database=/firebird/data/DB-GBCMOTOS.gdb;User=SYSDBA;Password=masterkey;Charset=WIN1252" `
  --flexxus-compras "DataSource=localhost;Port=3051;Database=/firebird/data/DB-MLT-GBCMOTOS.gdb;User=SYSDBA;Password=masterkey;Charset=WIN1252" `
  --erp "Host=localhost;Port=5433;Database=erp;Username=erp;Password=erp"
```

- Primero simula: compará los totales con los de Flexxus. Después, el mismo comando con `--aplicar`.
- Quedan en la cuenta corriente con su tipo, número, fecha y vencimiento originales, y se cobran o pagan como cualquier otro.
  No entran en las ventas, el stock ni el Libro IVA: eso ya se declaró con Flexxus.
- El día que se deje de usar Flexxus, corré todo otra vez con una copia nueva: agrega lo que apareció, corrige lo que cambió y quita lo
  que ya se saldó. Lo que ya se cobró o se pagó en el ERP no se toca, y sale un aviso.

## Fotos de los artículos

Se cargan aparte, desde una carpeta de la PC. No hace falta subir las fotos a ningún lado: el importador lee la carpeta,
usa solo las que son de algún artículo, las achica (quedan en unos 200 KB) y las guarda en la base. A la carpeta no le cambia nada.

1. Descomprimí el `.rar` en una carpeta, por ejemplo `C:\Fotos` (clic derecho, "Extraer todo", o con WinRAR o 7-Zip). Las subcarpetas también se leen.
   Si la PC está en la red del negocio, en lugar de descomprimir se puede usar la carpeta compartida (ej. `\\SERVIDOR\Sistema\Fotos`).
2. Simulá, desde la carpeta del repo:

```powershell
dotnet run --project src/ErpRepuestos.Importador -- `
  --fotos "C:\Fotos" --por-nombre `
  --flexxus "DataSource=localhost;Port=3051;Database=/firebird/data/DB-GBCMOTOS.gdb;User=SYSDBA;Password=masterkey;Charset=WIN1252" `
  --erp "Host=localhost;Port=5433;Database=erp;Username=erp;Password=erp"
```

3. Abrí `fotos-importadas.csv` (queda en la carpeta del repo) y mirá que cada foto vaya con su artículo.
4. Repetí el comando con `--aplicar` al final.

- `--flexxus` usa las fotos que cada artículo ya tiene enlazadas. Son pocas: la mayoría de los artículos no tiene ninguna.
- `--por-nombre` suma los archivos cuyo nombre empieza con el código, ej. `2832 Bujia.jpg`. Si hay varios del mismo código, va el primero
  por orden alfabético. Se puede usar sin `--flexxus`.
- Un artículo que ya tiene foto en el ERP no se toca, así que se puede cortar y volver a correr.
