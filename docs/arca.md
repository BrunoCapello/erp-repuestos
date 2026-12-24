# Factura electrónica (ARCA)

Al confirmar una factura, nota de crédito o de débito en blanco, el servidor le pide el CAE a ARCA (web service WSFEv1). Se configura en
**Configuración > Empresa > Factura electrónica**. Viene desactivada: hasta que se active, las facturas dicen "Documento no válido como factura".

## Qué hace falta

- El CUIT cargado en **Datos de la empresa**.
- Un punto de venta de ARCA del tipo "web services", cargado en **Puntos de venta**.
- Un certificado digital y su clave privada, asociados al servicio de facturación electrónica.

El certificado (`.crt`) solo no alcanza: sin la clave (`.key`, o un `.pfx` que trae los dos) no se puede firmar. ARCA nunca tiene la clave,
así que si se perdió hay que pedir otro certificado.

## Pedir un certificado nuevo

Conviene uno propio para este sistema: ARCA da un solo permiso por vez (12 horas) a cada certificado, y dos programas con el mismo se traban.

1. En la pantalla, elegir **ARCA: Real** y tocar **Pedir uno nuevo…**. Guarda un archivo `.csr`; la clave queda en el servidor.
2. En ARCA, con clave fiscal, entrar a **Administración de Certificados Digitales**, agregar un alias y subir el `.csr`. Descargar el `.crt`.
3. En **Administrador de Relaciones de Clave Fiscal**, delegar el web service **Facturación Electrónica** al alias (figura como "computador fiscal").
4. En la pantalla, buscar el `.crt` y tocar **Cargar certificado**.

Las guías oficiales están en <https://www.arca.gob.ar/ws/documentacion/certificados.asp>. Para el ambiente de pruebas es igual, pero el
certificado se saca en **WSASS**.

## Activar

1. **ARCA: De pruebas** > **Hacer factura de prueba**: pide un CAE de mentira por $ 121. No vale ni se graba.
2. **ARCA: Real** > **Probar conexión**: no emite nada. Muestra el último número de ARCA y el próximo de acá.
3. **Seguir la numeración de ARCA**, si no coinciden.
4. **Activar**.

**Dos sistemas no pueden facturar con el mismo punto de venta**: ARCA exige números corridos. Al pasar desde otro sistema hay que dejar de
facturar en él, repetir los pasos 2 y 3 y recién ahí activar. La otra opción es dar de alta un punto de venta nuevo.

## Qué pasa cuando algo falla

| Caso | Qué hace |
|---|---|
| ARCA rechaza (CUIT inactivo, fecha fuera de rango…) | No graba nada, muestra el motivo y el número queda libre. |
| ARCA no contesta en 10 segundos | Graba la venta y queda "Espera CAE". Se pide solo cada 5 minutos, y aparece un aviso en Inicio. |
| ARCA autorizó pero se cortó la respuesta | Consulta ese número y recupera el mismo CAE: no factura dos veces. |
| El número ya está usado en ARCA | Avisa que se facturó desde otro lado. |

Mientras haya uno esperando, los siguientes de la misma letra también esperan. Si uno que espera es rechazado por el CUIT, se corrige en la
ficha del cliente y se vuelve a pedir. Con más de 5 días de atraso ARCA no acepta la fecha original: sale con la del día.

## Reglas

- Letra A para responsables inscriptos **y monotributistas**; B para el resto.
- La nota de crédito o de débito informa la factura que corrige. Sin factura, informa el período: del 1.º del mes a la fecha de la nota.
- La impresa lleva CAE, vencimiento, QR y código de comprobante. En la B, el IVA contenido (Ley 27.743); en la A a un monotributista, la
  leyenda de la Ley 27.618.
- No emite Factura de Crédito Electrónica MiPyME, exportación ni percepciones.

## Dónde queda el certificado

En la PC del servidor, en `%LOCALAPPDATA%\ErpRepuestos\arca` del usuario que corre la API (se cambia con `Erp:Arca:Carpeta`). No va a la
base ni a los backups y la API no lo devuelve: hay que guardar una copia aparte. Al cambiar de PC, se carga de nuevo.
