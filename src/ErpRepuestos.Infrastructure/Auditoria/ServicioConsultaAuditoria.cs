using System.Text.Json;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Seguridad;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Auditoria;

/// <summary>
/// Consulta de la auditoría para la pantalla: filtra, pagina y traduce cada registro a texto legible
/// (acción en castellano, nombre del registro afectado en vez de su Id, cambios campo por campo).
/// Solo lee: la auditoría nunca se modifica.
/// </summary>
public sealed class ServicioConsultaAuditoria(ErpDbContext contexto)
{
    public const int TamanoMaximo = 200;

    private static readonly Dictionary<AccionAuditoria, string> TextosAccion = new()
    {
        [AccionAuditoria.Alta] = "Alta",
        [AccionAuditoria.Modificacion] = "Modificación",
        [AccionAuditoria.Baja] = "Baja",
        [AccionAuditoria.IngresoCorrecto] = "Ingreso",
        [AccionAuditoria.IngresoFallido] = "Ingreso fallido",
        [AccionAuditoria.UsuarioBloqueado] = "Usuario bloqueado",
        [AccionAuditoria.CambioDeClave] = "Cambio de clave",
        [AccionAuditoria.ReseteoDeClave] = "Reseteo de clave",
        [AccionAuditoria.Desbloqueo] = "Desbloqueo",
    };

    private static readonly Dictionary<string, string> TextosEntidad = new()
    {
        [nameof(Usuario)] = "Usuario",
        [nameof(Rol)] = "Rol",
        [nameof(Deposito)] = "Depósito",
        [nameof(PuntoVentaCircuito)] = "Punto de venta",
        [nameof(FormatoEtiquetas)] = "Formato de etiquetas",
        ["Articulo"] = "Artículo",
        ["FotoArticulo"] = "Foto de artículo",
        ["ArticuloProveedor"] = "Proveedor de artículo",
        ["DescuentoCliente"] = "Descuento de cliente",
        ["CotizacionDolar"] = "Cotización del dólar",
        ["TramoPrecio"] = "Tramo de precios",
        ["ComprobanteCompra"] = "Comprobante de compra",
        ["ItemCompra"] = "Renglón de compra",
        ["CuentaBancaria"] = "Cuenta bancaria",
        ["PagoProveedor"] = "Pago a proveedor",
        ["ChequePropio"] = "Cheque propio",
        ["MovimientoFondos"] = "Movimiento de fondos",
        ["ItemTabla"] = "Tabla auxiliar",
        ["SucursalBanco"] = "Sucursal de banco",
        ["ClaveModo"] = "Clave de modo",
        ["ConfiguracionBackups"] = "Backups",
        ["ConfiguracionArca"] = "Factura electrónica",
    };

    public async Task<FiltrosAuditoriaDto> FiltrosAsync(CancellationToken ct = default)
    {
        var usuarios = await contexto.Auditoria.Select(r => r.Usuario).Distinct().OrderBy(u => u).ToListAsync(ct);
        var entidades = await contexto.Auditoria.Select(r => r.Entidad).Distinct().OrderBy(e => e).ToListAsync(ct);
        return new FiltrosAuditoriaDto(
            usuarios,
            TextosAccion.Select(a => new OpcionDto(a.Key.ToString(), a.Value)).ToList(),
            entidades.Select(e => new OpcionDto(e, TextoEntidad(e))).ToList());
    }

    public async Task<PaginaDto<RegistroAuditoriaDto>> ConsultarAsync(
        DateTimeOffset? desde,
        DateTimeOffset? hasta,
        string? usuario,
        AccionAuditoria? accion,
        string? entidad,
        int pagina,
        int tamano,
        CancellationToken ct = default)
    {
        pagina = Math.Max(1, pagina);
        tamano = Math.Clamp(tamano, 1, TamanoMaximo);

        var consulta = contexto.Auditoria.AsNoTracking();
        if (desde is { } d)
        {
            consulta = consulta.Where(r => r.Fecha >= d.ToUniversalTime());
        }

        if (hasta is { } h)
        {
            consulta = consulta.Where(r => r.Fecha < h.ToUniversalTime());
        }

        if (!string.IsNullOrWhiteSpace(usuario))
        {
            consulta = consulta.Where(r => r.Usuario == usuario);
        }

        if (accion is { } a)
        {
            consulta = consulta.Where(r => r.Accion == a);
        }

        if (!string.IsNullOrWhiteSpace(entidad))
        {
            consulta = consulta.Where(r => r.Entidad == entidad);
        }

        var total = await consulta.CountAsync(ct);
        var filas = await consulta
            .OrderByDescending(r => r.Fecha).ThenByDescending(r => r.Id)
            .Skip((pagina - 1) * tamano).Take(tamano)
            .ToListAsync(ct);

        var nombres = await NombresDeRegistrosAsync(filas, ct);
        var items = filas.Select(r => new RegistroAuditoriaDto(
                r.Id,
                r.Fecha,
                r.Usuario,
                r.Accion.ToString(),
                TextosAccion.GetValueOrDefault(r.Accion, r.Accion.ToString()),
                r.Entidad,
                TextoEntidad(r.Entidad),
                r.EntidadId,
                nombres.GetValueOrDefault((r.Entidad, r.EntidadId)) ?? NombreBorrado(r),
                LeerCambios(r.Cambios)))
            .ToList();

        return new PaginaDto<RegistroAuditoriaDto>(items, total, pagina, tamano);
    }

    private static string TextoEntidad(string entidad) => TextosEntidad.GetValueOrDefault(entidad, entidad);

    /// <summary>Busca el nombre actual de cada registro afectado (usuario, rol, depósito).</summary>
    private async Task<Dictionary<(string, string), string>> NombresDeRegistrosAsync(
        List<RegistroAuditoria> filas, CancellationToken ct)
    {
        List<Guid> Ids(string entidad) => filas
            .Where(f => f.Entidad == entidad && Guid.TryParse(f.EntidadId, out _))
            .Select(f => Guid.Parse(f.EntidadId)).Distinct().ToList();

        var resultado = new Dictionary<(string, string), string>();
        var idsUsuarios = Ids(nameof(Usuario));
        foreach (var u in await contexto.Users.Where(u => idsUsuarios.Contains(u.Id)).Select(u => new { u.Id, u.UserName }).ToListAsync(ct))
        {
            resultado[(nameof(Usuario), u.Id.ToString())] = u.UserName!;
        }

        var idsRoles = Ids(nameof(Rol));
        foreach (var r in await contexto.Roles.Where(r => idsRoles.Contains(r.Id)).Select(r => new { r.Id, r.Name }).ToListAsync(ct))
        {
            resultado[(nameof(Rol), r.Id.ToString())] = r.Name!;
        }

        var idsDepositos = Ids(nameof(Deposito));
        foreach (var d in await contexto.Depositos.Where(d => idsDepositos.Contains(d.Id)).Select(d => new { d.Id, d.Nombre }).ToListAsync(ct))
        {
            resultado[(nameof(Deposito), d.Id.ToString())] = d.Nombre;
        }

        return resultado;
    }

    /// <summary>Si el registro ya no existe (por ejemplo un rol borrado), usa el nombre que quedó en los cambios.</summary>
    private static string? NombreBorrado(RegistroAuditoria r) =>
        LeerCambios(r.Cambios).FirstOrDefault(c => c.Campo is "Nombre" or "Usuario") is { } c ? c.Antes ?? c.Despues : null;

    /// <summary>
    /// Convierte el JSON de cambios en filas: { "Campo": { "antes": x, "despues": y } } da una fila por campo;
    /// otras formas (por ejemplo { "Permisos": { "agregados": [...], "quitados": [...] } }) dan una fila por clave.
    /// </summary>
    public static IReadOnlyList<CambioDto> LeerCambios(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var documento = JsonDocument.Parse(json);
            if (documento.RootElement.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            var cambios = new List<CambioDto>();
            foreach (var campo in documento.RootElement.EnumerateObject())
            {
                if (campo.Value.ValueKind != JsonValueKind.Object)
                {
                    cambios.Add(new CambioDto(NombreDeCampo(campo.Name), null, Texto(campo.Value)));
                    continue;
                }

                var nombre = NombreDeCampo(campo.Name);
                var propiedades = campo.Value.EnumerateObject().ToList();
                if (propiedades.All(p => p.Name is "antes" or "despues"))
                {
                    cambios.Add(new CambioDto(
                        nombre,
                        campo.Value.TryGetProperty("antes", out var antes) ? Texto(antes) : null,
                        campo.Value.TryGetProperty("despues", out var despues) ? Texto(despues) : null));
                }
                else
                {
                    foreach (var p in propiedades)
                    {
                        cambios.Add(new CambioDto($"{nombre} ({p.Name})", null, Texto(p.Value)));
                    }
                }
            }

            return cambios;
        }
        catch (JsonException)
        {
            return [new CambioDto("Cambios", null, json)];
        }
    }

    /// <summary>"NombreCompleto" → "Nombre completo".</summary>
    private static string NombreDeCampo(string campo) =>
        string.Concat(campo.Select((c, i) => i > 0 && char.IsUpper(c) && campo[i - 1] != ' ' ? " " + char.ToLowerInvariant(c) : c.ToString()));

    private static string? Texto(JsonElement valor) => valor.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String => valor.GetString(),
        JsonValueKind.True => "Sí",
        JsonValueKind.False => "No",
        JsonValueKind.Array => string.Join(", ", valor.EnumerateArray().Select(Texto)),
        _ => valor.GetRawText(),
    };
}
