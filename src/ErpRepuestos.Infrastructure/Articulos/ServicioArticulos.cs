using System.Globalization;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Inventario;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ErpRepuestos.Infrastructure.Articulos;

/// <summary>
/// Alta, edición, baja y búsqueda de artículos. Los precios se calculan al vuelo con la tabla de tramos y la
/// cotización vigente, así cambiar el dólar o un porcentaje actualiza todos los precios sin tocar cada artículo.
/// </summary>
public sealed class ServicioArticulos(ErpDbContext contexto, ServicioTablaPrecios precios, TimeProvider reloj)
{
    public const int TamanoMaximo = 200;

    private const int MaximoParaElegir = 100;
    private const int MaximoCodigos = 5000;

    /// <summary>El listado de artículos. El texto busca por código propio, código de origen o descripción (<see cref="BuscadorArticulos"/>).</summary>
    public async Task<PaginaDto<ArticuloResumenDto>> BuscarAsync(FiltroArticulosDto filtro, CancellationToken ct = default)
    {
        var pagina = Math.Max(1, filtro.Pagina ?? 1);
        var tamano = Math.Clamp(filtro.Tamano ?? 50, 1, TamanoMaximo);

        var consulta = contexto.Articulos.AsNoTracking();
        if (filtro.Inactivos != true && filtro.SoloInactivos != true)
        {
            consulta = consulta.Where(a => a.Activo);
        }

        if (filtro.Rubro is { } r)
        {
            consulta = consulta.Where(a => a.RubroId == r);
        }

        if (filtro.Familia is { } f)
        {
            consulta = consulta.Where(a => a.FamiliaId == f);
        }

        if (filtro.Marca is { } m)
        {
            consulta = consulta.Where(a => a.MarcaId == m);
        }

        if (filtro.CodigoDesde is { } cd)
        {
            consulta = consulta.Where(a => a.CodigoNumero >= cd);
        }

        if (filtro.CodigoHasta is { } ch)
        {
            consulta = consulta.Where(a => a.CodigoNumero <= ch);
        }

        if (filtro.AltaDesde is { } ad)
        {
            var desde = ad.ToUniversalTime();
            consulta = consulta.Where(a => a.CreadoEn >= desde);
        }

        if (filtro.AltaHasta is { } ah)
        {
            var hasta = ah.ToUniversalTime();
            consulta = consulta.Where(a => a.CreadoEn < hasta);
        }

        if (filtro.SoloWeb == true)
        {
            consulta = consulta.Where(a => a.PublicarWeb);
        }

        if (filtro.SoloDestacados == true)
        {
            consulta = consulta.Where(a => a.DestacadoWeb);
        }

        if (filtro.SoloInactivos == true)
        {
            consulta = consulta.Where(a => !a.Activo);
        }

        if (!string.IsNullOrWhiteSpace(filtro.CodigoBarras))
        {
            var prefijo = $"{EscaparLike(filtro.CodigoBarras.Trim())}%";
            consulta = consulta.Where(a => a.CodigoBarras != null && EF.Functions.ILike(a.CodigoBarras, prefijo));
        }

        if (filtro.Proveedor is { } idProveedor)
        {
            consulta = consulta.Where(a => a.Proveedores.Any(p => p.ProveedorId == idProveedor));
        }

        var (encontrados, orden) = await consulta.FiltrarPorTextoAsync(filtro.Texto, filtro.Proveedor, ct);
        var total = await encontrados.CountAsync(ct);
        var filas = await orden.Aplicar(encontrados)
            .ThenBy(a => a.Descripcion)
            .ThenBy(a => a.Codigo)
            .Skip((pagina - 1) * tamano)
            .Take(tamano)
            .Select(a => new
            {
                Articulo = a,
                Marca = a.Marca != null ? a.Marca.Nombre : null,
                Rubro = a.Rubro != null ? a.Rubro.Nombre : null,
                Familia = a.Familia != null ? a.Familia.Nombre : null,
            })
            .ToListAsync(ct);

        var items = await AResumenAsync(filas.Select(f => (f.Articulo, f.Marca, f.Rubro, f.Familia)).ToList(), filtro.Texto, filtro.Proveedor, ct);
        return new PaginaDto<ArticuloResumenDto>(items, total, pagina, tamano);
    }

    /// <summary>Para elegir un artículo activo desde otra pantalla: por código propio, de origen o descripción.</summary>
    public async Task<BusquedaArticulosDto<ArticuloResumenDto>> ElegirAsync(string? texto, CancellationToken ct = default)
    {
        var (porCodigo, articulos) = await contexto.Articulos.AsNoTracking().Include(a => a.Marca).Include(a => a.Rubro).Include(a => a.Familia)
            .Where(a => a.Activo).BuscarAsync(texto, null, MaximoParaElegir, ct);
        return new BusquedaArticulosDto<ArticuloResumenDto>(porCodigo,
            await AResumenAsync(articulos.Select(a => (a, a.Marca?.Nombre, a.Rubro?.Nombre, a.Familia?.Nombre)).ToList(), texto, null, ct));
    }

    private async Task<List<ArticuloResumenDto>> AResumenAsync(
        IReadOnlyList<(Articulo Articulo, string? Marca, string? Rubro, string? Familia)> filas, string? texto, Guid? proveedorId, CancellationToken ct)
    {
        var tabla = await precios.ObtenerAsync(ct);
        var proveedores = await contexto.ProveedoresDeAsync(filas.Select(f => f.Articulo.Id).ToList(), ct);
        return filas.Select(f =>
            {
                var proveedor = proveedores[f.Articulo.Id].DelTexto(texto, proveedorId);
                return new ArticuloResumenDto(f.Articulo.Id, f.Articulo.Codigo, f.Articulo.Descripcion, f.Marca, f.Rubro,
                    f.Articulo.MonedaCosto.ToString(), f.Articulo.Costo, Precios(f.Articulo, tabla), f.Articulo.Activo, f.Articulo.PublicarWeb,
                    f.Articulo.PermiteStockNegativo, f.Familia, proveedor?.RazonSocial, proveedor?.CodigoArticulo);
            })
            .ToList();
    }

    /// <summary>Los proveedores activos, para elegirlos en la ficha o en el filtro.</summary>
    public async Task<IReadOnlyList<OpcionProveedorDto>> ProveedoresAsync(CancellationToken ct = default) =>
        await contexto.Proveedores.AsNoTracking().Where(p => p.Activo).OrderBy(p => p.RazonSocial).ThenBy(p => p.Codigo)
            .Select(p => new OpcionProveedorDto(p.Id, p.Codigo, p.RazonSocial)).ToListAsync(ct);

    public async Task<ArticuloDto?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var articulo = await contexto.Articulos.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        return articulo is null ? null : await FichaAsync(articulo, ct);
    }

    /// <summary>Ubicaciones que ya usa algún artículo, para elegirlas de una lista.</summary>
    public async Task<IReadOnlyList<string>> UbicacionesAsync(CancellationToken ct = default) =>
        await contexto.Articulos.Where(a => a.Ubicacion != null).Select(a => a.Ubicacion!).Distinct().OrderBy(u => u).ToListAsync(ct);

    /// <summary>
    /// Busca por el código tal cual se escribió. Si no hay ninguno así y un solo artículo vale lo mismo como número
    /// (se escribió "123" y el código es "0123"), devuelve ese.
    /// </summary>
    public async Task<ArticuloDto?> ObtenerPorCodigoAsync(string codigo, CancellationToken ct = default)
    {
        codigo = codigo.Trim();
        var articulo = await contexto.Articulos.AsNoTracking().FirstOrDefaultAsync(a => a.Codigo == codigo, ct);
        if (articulo is null && Articulo.CodigoValido(codigo) && long.TryParse(codigo, out var numero))
        {
            var mismos = await contexto.Articulos.AsNoTracking().Where(a => a.CodigoNumero == numero).Take(2).ToListAsync(ct);
            articulo = mismos.Count == 1 ? mismos[0] : null;
        }

        return articulo is null ? null : await FichaAsync(articulo, ct);
    }

    /// <param name="partes">Lo que puede cargar quien lo pide. null: todo.</param>
    public async Task<Resultado<ArticuloDto>> CrearAsync(GuardarArticuloDto datos, PartesArticulo? partes = null)
    {
        datos = Permitido(datos, null, partes ?? PartesArticulo.Todas);
        var error = await ValidarAsync(datos, idActual: null);
        if (error is not null)
        {
            return error;
        }

        var pedido = string.IsNullOrWhiteSpace(datos.Codigo) ? null : datos.Codigo.Trim();
        if (pedido is not null)
        {
            if (!Articulo.CodigoValido(pedido) || pedido.All(c => c == '0'))
            {
                return Resultado<ArticuloDto>.Invalido("codigo",
                    $"El código tiene que ser un número mayor a cero, de hasta {Articulo.LargoMaximoCodigo} dígitos.");
            }

            if (await contexto.Articulos.AnyAsync(a => a.Codigo == pedido))
            {
                return Resultado<ArticuloDto>.Invalido("codigo", $"Ya existe un artículo con el código {pedido}.");
            }
        }

        // Si dos usuarios crean a la vez, uno choca con el índice único y se reintenta con el número siguiente.
        for (var intento = 0; ; intento++)
        {
            var articulo = new Articulo { Descripcion = "" };
            Aplicar(articulo, datos, nuevo: true);
            articulo.Codigo = pedido ?? ((await contexto.Articulos.MaxAsync(a => (long?)a.CodigoNumero) ?? 0) + 1).ToString(CultureInfo.InvariantCulture);
            contexto.Articulos.Add(articulo);
            try
            {
                await contexto.SaveChangesAsync();
                return Resultado<ArticuloDto>.Ok(await FichaAsync(articulo));
            }
            catch (DbUpdateException e) when (pedido is null && intento < 3
                && e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Se descartan el artículo y el registro de auditoría que había preparado el interceptor.
                foreach (var pendiente in contexto.ChangeTracker.Entries().Where(x => x.State == EntityState.Added).ToList())
                {
                    pendiente.State = EntityState.Detached;
                }
            }
        }
    }

    /// <param name="partes">Lo que puede cambiar quien lo pide; el resto queda como estaba. null: todo.</param>
    public async Task<Resultado<ArticuloDto>> EditarAsync(Guid id, GuardarArticuloDto datos, PartesArticulo? partes = null)
    {
        var articulo = await contexto.Articulos.Include(a => a.Proveedores).FirstOrDefaultAsync(a => a.Id == id);
        if (articulo is null)
        {
            return Resultado<ArticuloDto>.NoEncontrado();
        }

        datos = Permitido(datos, articulo, partes ?? PartesArticulo.Todas);
        var error = await ValidarAsync(datos, id);
        if (error is not null)
        {
            return error;
        }

        if (!string.IsNullOrWhiteSpace(datos.Codigo) && datos.Codigo.Trim() != articulo.Codigo)
        {
            return Resultado<ArticuloDto>.Invalido("codigo", "El código de un artículo no se cambia.");
        }

        Aplicar(articulo, datos, nuevo: false);
        await contexto.SaveChangesAsync();
        return Resultado<ArticuloDto>.Ok(await FichaAsync(articulo));
    }

    public async Task<Resultado<ArticuloDto>> CambiarActivoAsync(Guid id, bool activo)
    {
        var articulo = await contexto.Articulos.FirstOrDefaultAsync(a => a.Id == id);
        if (articulo is null)
        {
            return Resultado<ArticuloDto>.NoEncontrado();
        }

        if (activo)
        {
            articulo.Reactivar();
        }
        else
        {
            articulo.DarDeBaja();
        }

        await contexto.SaveChangesAsync();
        return Resultado<ArticuloDto>.Ok(await FichaAsync(articulo));
    }

    /// <summary>El apartado de artículos inactivos.</summary>
    public async Task<PaginaDto<ArticuloInactivoDto>> InactivosAsync(string? texto, int? pagina, CancellationToken ct = default)
    {
        var r = await BuscarAsync(new FiltroArticulosDto(texto, SoloInactivos: true, Pagina: pagina, Tamano: 100), ct);
        var ids = r.Items.Select(a => a.Id).ToList();
        var stock = await StockAsync(ids, ct);
        var pedido = await contexto.ComprometidoAsync(ids, ct);
        return new PaginaDto<ArticuloInactivoDto>(r.Items.Select(a => new ArticuloInactivoDto(a.Id, a.Codigo, a.Descripcion, a.Marca, a.Rubro, a.Proveedor,
            stock.GetValueOrDefault(a.Id), pedido.GetValueOrDefault(a.Id))).ToList(), r.Total, r.Pagina, r.TamanoPagina);
    }

    /// <summary>
    /// Por código exacto: "9940" y "09940" pueden ser dos artículos, así que uno que no está no se adivina, se informa.
    /// </summary>
    public async Task<Resultado<CambioActivosDto>> CambiarActivosAsync(CambiarActivosDto pedido, CancellationToken ct = default)
    {
        var codigos = pedido.Codigos.Select(c => c.Trim()).Where(c => c.Length > 0).Distinct().ToList();
        if (codigos.Count is 0 or > MaximoCodigos)
        {
            return Resultado<CambioActivosDto>.Invalido("codigos", $"Poné entre 1 y {MaximoCodigos} códigos.");
        }

        var articulos = await contexto.Articulos.Include(a => a.Marca).Include(a => a.Rubro).Where(a => codigos.Contains(a.Codigo)).ToListAsync(ct);
        var cambian = articulos.Where(a => a.Activo != pedido.Activo).OrderBy(a => a.CodigoNumero).ThenBy(a => a.Codigo).ToList();
        var ids = cambian.Select(a => a.Id).ToList();
        var stock = await StockAsync(ids, ct);
        var comprometido = await contexto.ComprometidoAsync(ids, ct);
        var proveedores = await contexto.ProveedoresDeAsync(ids, ct);
        var resultado = new CambioActivosDto(
            cambian.Select(a => new ArticuloInactivoDto(a.Id, a.Codigo, a.Descripcion, a.Marca?.Nombre, a.Rubro?.Nombre,
                proveedores[a.Id].DelTexto(null, null)?.RazonSocial, stock.GetValueOrDefault(a.Id), comprometido.GetValueOrDefault(a.Id))).ToList(),
            articulos.Where(a => a.Activo == pedido.Activo).Select(a => a.Codigo).Order().ToList(),
            codigos.Except(articulos.Select(a => a.Codigo)).ToList());
        if (!pedido.Simular)
        {
            foreach (var a in cambian)
            {
                if (pedido.Activo)
                {
                    a.Reactivar();
                }
                else
                {
                    a.DarDeBaja();
                }
            }

            await contexto.SaveChangesAsync(ct);
        }

        return Resultado<CambioActivosDto>.Ok(resultado);
    }

    /// <summary>Por código exacto, igual que <see cref="CambiarActivosAsync"/>. También a los inactivos, por si vuelven.</summary>
    public async Task<Resultado<CargaMarcasDto>> CargarMarcasAsync(CargarMarcasDto pedido, CancellationToken ct = default)
    {
        var filas = pedido.Articulos.Select(a => (Codigo: a.Codigo.Trim(), Marca: a.Marca.Trim())).Where(a => a.Codigo.Length > 0).ToList();
        if (filas.Count is 0 or > MaximoCodigos)
        {
            return Resultado<CargaMarcasDto>.Invalido("articulos", $"Poné entre 1 y {MaximoCodigos} artículos.");
        }

        if (filas.FirstOrDefault(f => f.Marca.Length is 0 or > 100) is { Codigo: not null } mala)
        {
            return Resultado<CargaMarcasDto>.Invalido("articulos", $"La marca del artículo {mala.Codigo} tiene que tener entre 1 y 100 caracteres.");
        }

        var porCodigo = new Dictionary<string, string>();
        foreach (var (codigo, marca) in filas)
        {
            if (!porCodigo.TryAdd(codigo, marca) && !porCodigo[codigo].Equals(marca, StringComparison.OrdinalIgnoreCase))
            {
                return Resultado<CargaMarcasDto>.Invalido("articulos", $"El artículo {codigo} está dos veces, con {porCodigo[codigo]} y con {marca}.");
            }
        }

        var codigos = porCodigo.Keys.ToList();
        var articulos = await contexto.Articulos.Include(a => a.Marca).Where(a => codigos.Contains(a.Codigo)).ToListAsync(ct);
        var cambian = articulos.Where(a => !porCodigo[a.Codigo].Equals(a.Marca?.Nombre, StringComparison.OrdinalIgnoreCase))
            .OrderBy(a => a.CodigoNumero).ThenBy(a => a.Codigo).ToList();
        var marcas = (await contexto.Marcas.ToListAsync(ct)).ToDictionary(m => m.Nombre, StringComparer.OrdinalIgnoreCase);
        var nuevas = cambian.Select(a => porCodigo[a.Codigo]).Distinct(StringComparer.OrdinalIgnoreCase).Where(m => !marcas.ContainsKey(m)).Order().ToList();
        var resultado = new CargaMarcasDto(
            cambian.Select(a => new CambioMarcaDto(a.Codigo, a.Descripcion, Marca.Definida(a.Marca?.Nombre) ? a.Marca!.Nombre : null,
                marcas.GetValueOrDefault(porCodigo[a.Codigo])?.Nombre ?? porCodigo[a.Codigo])).ToList(),
            articulos.Count - cambian.Count,
            codigos.Except(articulos.Select(a => a.Codigo)).ToList(),
            nuevas);
        if (!pedido.Simular)
        {
            foreach (var nombre in nuevas)
            {
                contexto.Marcas.Add(marcas[nombre] = new Marca { Nombre = nombre });
            }

            foreach (var a in cambian)
            {
                var marca = marcas[porCodigo[a.Codigo]];
                marca.Reactivar(); // si estaba dada de baja, vuelve: ahora tiene artículos
                a.MarcaId = marca.Id;
            }

            await contexto.SaveChangesAsync(ct);
        }

        return Resultado<CargaMarcasDto>.Ok(resultado);
    }

    private Task<Dictionary<Guid, decimal>> StockAsync(List<Guid> articulos, CancellationToken ct) =>
        contexto.Stock.Where(s => articulos.Contains(s.ArticuloId)).GroupBy(s => s.ArticuloId)
            .Select(g => new { g.Key, Total = g.Sum(s => s.Cantidad) }).ToDictionaryAsync(g => g.Key, g => g.Total, ct);

    public async Task<FotoArticuloDto?> FotoAsync(Guid id, CancellationToken ct = default) =>
        await contexto.FotosArticulo.AsNoTracking().Where(f => f.ArticuloId == id).Select(f => new FotoArticuloDto(f.Datos)).FirstOrDefaultAsync(ct);

    /// <summary>Pone la foto, la cambia o (sin datos) la saca.</summary>
    public async Task<Resultado<ArticuloDto>> GuardarFotoAsync(Guid id, FotoArticuloDto pedido, CancellationToken ct = default)
    {
        var articulo = await contexto.Articulos.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (articulo is null)
        {
            return Resultado<ArticuloDto>.NoEncontrado();
        }

        var datos = pedido.Datos is { Length: > 0 } ? pedido.Datos : null;
        if (datos is not null && (datos.Length > FotoArticulo.TamanoMaximo || !Imagenes.EsImagen(datos)))
        {
            return Resultado<ArticuloDto>.Invalido("datos", "La foto tiene que ser una imagen PNG o JPG de hasta 1 MB.");
        }

        var foto = await contexto.FotosArticulo.FirstOrDefaultAsync(f => f.ArticuloId == id, ct);
        if (datos is null)
        {
            if (foto is not null)
            {
                contexto.FotosArticulo.Remove(foto);
            }
        }
        else if (foto is null)
        {
            contexto.FotosArticulo.Add(new FotoArticulo { ArticuloId = id, Datos = datos });
        }
        else
        {
            foto.Datos = datos;
        }

        articulo.FotoCargadaEn = datos is null ? null : reloj.GetUtcNow();
        await contexto.SaveChangesAsync(ct);
        return Resultado<ArticuloDto>.Ok(await FichaAsync(articulo, ct));
    }

    /// <summary>
    /// Deja de lo pedido solo las partes que la persona puede cambiar; el resto sale del artículo, o queda vacío si es nuevo.
    /// Así, quien acomoda el depósito guarda la ubicación aunque la pantalla mande la ficha entera.
    /// </summary>
    private static GuardarArticuloDto Permitido(GuardarArticuloDto pedido, Articulo? a, PartesArticulo partes)
    {
        var actual = a is null
            ? new GuardarArticuloDto(null, "", null, null, null, nameof(Moneda.Pesos), 0, null, null, nameof(AlicuotaIva.General), null, null, null, 0, null)
            : new GuardarArticuloDto(null, a.Descripcion, a.RubroId, a.FamiliaId, a.MarcaId, a.MonedaCosto.ToString(), a.Costo, a.MargenPublico, a.MargenMayorista,
                a.AlicuotaIva.ToString(), a.CodigoBarras, a.CodigosAlternativos, a.Aplicaciones, a.StockMinimo, a.Observaciones, a.PermiteStockNegativo,
                a.PublicarWeb, a.DestacadoWeb, a.DescripcionWeb, a.Ubicacion, a.MargenMecanicos, a.DescuentoMaximoPublico, a.DescuentoMaximoMayorista,
                a.DescuentoMaximoMecanicos, a.ImpuestoInterno, a.GarantiaMeses, a.StockOptimo, a.StockMaximo, a.PosicionArancelaria,
                [.. a.Proveedores.Select(v => new GuardarArticuloProveedorDto(v.ProveedorId, v.CodigoArticulo, v.Precio, v.MonedaPrecio.ToString()))]);

        var salida = partes.Datos ? pedido : actual with { Codigo = pedido.Codigo };
        salida = salida with { Ubicacion = partes.Ubicacion ? pedido.Ubicacion : actual.Ubicacion };
        var precios = partes.Precios ? pedido : actual;
        salida = salida with
        {
            MonedaCosto = precios.MonedaCosto,
            Costo = precios.Costo,
            MargenPublico = precios.MargenPublico,
            MargenMayorista = precios.MargenMayorista,
            MargenMecanicos = precios.MargenMecanicos,
            AlicuotaIva = precios.AlicuotaIva,
            DescuentoMaximoPublico = precios.DescuentoMaximoPublico,
            DescuentoMaximoMayorista = precios.DescuentoMaximoMayorista,
            DescuentoMaximoMecanicos = precios.DescuentoMaximoMecanicos,
            ImpuestoInterno = precios.ImpuestoInterno,
        };

        // Los proveedores son datos del artículo, pero el precio de compra de cada uno es un precio.
        return salida with
        {
            Proveedores = salida.Proveedores?.Select(p =>
            {
                var precio = precios.Proveedores?.FirstOrDefault(x => x.ProveedorId == p.ProveedorId);
                return precio is null
                    ? partes.Precios ? p : p with { Precio = null, MonedaPrecio = nameof(Moneda.Pesos) }
                    : p with { Precio = precio.Precio, MonedaPrecio = precio.MonedaPrecio };
            }).ToList(),
        };
    }

    private async Task<Resultado<ArticuloDto>?> ValidarAsync(GuardarArticuloDto d, Guid? idActual)
    {
        if (string.IsNullOrWhiteSpace(d.Descripcion) || d.Descripcion.Trim().Length > 200)
        {
            return Resultado<ArticuloDto>.Invalido("descripcion", "La descripción es obligatoria (hasta 200 caracteres).");
        }

        if (!EsNombreDe<Moneda>(d.MonedaCosto))
        {
            return Resultado<ArticuloDto>.Invalido("monedaCosto", "La moneda del costo tiene que ser Pesos o Dolares.");
        }

        if (!EsNombreDe<AlicuotaIva>(d.AlicuotaIva))
        {
            return Resultado<ArticuloDto>.Invalido("alicuotaIva", "La alícuota de IVA tiene que ser General, Reducida o Exento.");
        }

        if (d.Costo < 0)
        {
            return Resultado<ArticuloDto>.Invalido("costo", "El costo no puede ser negativo.");
        }

        if (d.MargenPublico is < -100 or > 10_000)
        {
            return Resultado<ArticuloDto>.Invalido("margenPublico", "El porcentaje tiene que estar entre -100 % y 10.000 %.");
        }

        if (d.MargenMayorista is < -100 or > 10_000)
        {
            return Resultado<ArticuloDto>.Invalido("margenMayorista", "El porcentaje tiene que estar entre -100 % y 10.000 %.");
        }

        if (d.MargenMecanicos is < -100 or > 10_000)
        {
            return Resultado<ArticuloDto>.Invalido("margenMecanicos", "El porcentaje tiene que estar entre -100 % y 10.000 %.");
        }

        foreach (var (campo, valor) in new[]
        {
            ("descuentoMaximoPublico", d.DescuentoMaximoPublico),
            ("descuentoMaximoMayorista", d.DescuentoMaximoMayorista),
            ("descuentoMaximoMecanicos", d.DescuentoMaximoMecanicos),
        })
        {
            if (valor is < 0 or > 100)
            {
                return Resultado<ArticuloDto>.Invalido(campo, "El descuento tiene que estar entre 0 % y 100 %.");
            }
        }

        if (d.Ubicacion?.Trim().Length > Articulo.LargoMaximoUbicacion)
        {
            return Resultado<ArticuloDto>.Invalido("ubicacion", $"La ubicación admite hasta {Articulo.LargoMaximoUbicacion} letras.");
        }

        if (d.PosicionArancelaria?.Trim().Length > Articulo.LargoMaximoPosicionArancelaria)
        {
            return Resultado<ArticuloDto>.Invalido("posicionArancelaria", $"La posición arancelaria admite hasta {Articulo.LargoMaximoPosicionArancelaria} letras.");
        }

        if (d.Proveedores is { Count: > 0 } proveedores)
        {
            var ids = proveedores.Select(p => p.ProveedorId).ToHashSet();
            if (ids.Count < proveedores.Count)
            {
                return Resultado<ArticuloDto>.Invalido("proveedores", "Hay un proveedor repetido.");
            }

            if (proveedores.Any(p => p.CodigoArticulo?.Trim().Length > ArticuloProveedor.LargoMaximoCodigo))
            {
                return Resultado<ArticuloDto>.Invalido("proveedores", $"El código del proveedor admite hasta {ArticuloProveedor.LargoMaximoCodigo} letras.");
            }

            if (proveedores.Any(p => p.Precio is < 0 || (p.Precio is { } precio && decimal.Round(precio, 4) != precio) || !Enum.TryParse<Moneda>(p.MonedaPrecio, out _)))
            {
                return Resultado<ArticuloDto>.Invalido("proveedores", "El precio del proveedor va en Pesos o Dolares, positivo y con hasta 4 decimales.");
            }

            if (await contexto.Proveedores.CountAsync(p => ids.Contains(p.Id)) < ids.Count)
            {
                return Resultado<ArticuloDto>.Invalido("proveedores", "Uno de los proveedores no existe.");
            }
        }

        if (d.DescripcionWeb?.Trim().Length > 4000)
        {
            return Resultado<ArticuloDto>.Invalido("descripcionWeb", "La descripción para la web admite hasta 4.000 caracteres.");
        }

        if (d.ImpuestoInterno is < 0 or > 100)
        {
            return Resultado<ArticuloDto>.Invalido("impuestoInterno", "Los impuestos internos van de 0 % a 100 %.");
        }

        if (d.GarantiaMeses is < 0 or > 240)
        {
            return Resultado<ArticuloDto>.Invalido("garantiaMeses", "La garantía va de 0 a 240 meses.");
        }

        if (d.StockMinimo < 0 || d.StockOptimo < 0 || d.StockMaximo < 0)
        {
            return Resultado<ArticuloDto>.Invalido("stockMinimo", "El stock mínimo, el óptimo y el máximo no pueden ser negativos.");
        }

        if ((d.StockOptimo > 0 && d.StockOptimo < d.StockMinimo) || (d.StockMaximo > 0 && d.StockMaximo < Math.Max(d.StockMinimo, d.StockOptimo)))
        {
            return Resultado<ArticuloDto>.Invalido("stockOptimo", "El stock óptimo tiene que estar entre el mínimo y el máximo.");
        }

        if (d.RubroId is { } r && !await contexto.Rubros.AnyAsync(x => x.Id == r))
        {
            return Resultado<ArticuloDto>.Invalido("rubroId", "El rubro no existe.");
        }

        if (d.FamiliaId is { } f && !await contexto.Familias.AnyAsync(x => x.Id == f))
        {
            return Resultado<ArticuloDto>.Invalido("familiaId", "La familia no existe.");
        }

        if (d.MarcaId is { } m && !await contexto.Marcas.AnyAsync(x => x.Id == m))
        {
            return Resultado<ArticuloDto>.Invalido("marcaId", "La marca no existe.");
        }

        var barras = d.CodigoBarras?.Trim();
        if (!string.IsNullOrEmpty(barras)
            && await contexto.Articulos.AnyAsync(a => a.CodigoBarras == barras && a.Id != idActual))
        {
            return Resultado<ArticuloDto>.Invalido("codigoBarras", $"El código de barras {barras} ya lo tiene otro artículo.");
        }

        return null;
    }

    private static void Aplicar(Articulo a, GuardarArticuloDto d, bool nuevo)
    {
        a.Descripcion = d.Descripcion.Trim();
        a.RubroId = d.RubroId;
        a.FamiliaId = d.FamiliaId;
        a.MarcaId = d.MarcaId;
        var moneda = Enum.Parse<Moneda>(d.MonedaCosto);
        if (nuevo || a.Costo != d.Costo || a.MonedaCosto != moneda)
        {
            a.MarcarCambioDeCosto(DateTimeOffset.UtcNow);
        }

        a.MonedaCosto = moneda;
        a.Costo = d.Costo;
        a.MargenPublico = d.MargenPublico;
        a.MargenMayorista = d.MargenMayorista;
        a.MargenMecanicos = d.MargenMecanicos;
        a.DescuentoMaximoPublico = d.DescuentoMaximoPublico;
        a.DescuentoMaximoMayorista = d.DescuentoMaximoMayorista;
        a.DescuentoMaximoMecanicos = d.DescuentoMaximoMecanicos;
        a.AlicuotaIva = Enum.Parse<AlicuotaIva>(d.AlicuotaIva);
        a.CodigoBarras = string.IsNullOrWhiteSpace(d.CodigoBarras) ? null : d.CodigoBarras.Trim();
        a.Aplicaciones = string.IsNullOrWhiteSpace(d.Aplicaciones) ? null : d.Aplicaciones.Trim();
        a.ImpuestoInterno = d.ImpuestoInterno;
        a.GarantiaMeses = d.GarantiaMeses is > 0 ? d.GarantiaMeses : null;
        a.StockMinimo = d.StockMinimo;
        a.StockOptimo = d.StockOptimo;
        a.StockMaximo = d.StockMaximo;
        a.Observaciones = string.IsNullOrWhiteSpace(d.Observaciones) ? null : d.Observaciones.Trim();
        a.PermiteStockNegativo = d.PermiteStockNegativo;
        a.PublicarWeb = d.PublicarWeb;
        a.DestacadoWeb = d.DestacadoWeb;
        a.DescripcionWeb = string.IsNullOrWhiteSpace(d.DescripcionWeb) ? null : d.DescripcionWeb.Trim();
        a.Ubicacion = string.IsNullOrWhiteSpace(d.Ubicacion) ? null : d.Ubicacion.Trim().ToUpperInvariant();

        a.PosicionArancelaria = string.IsNullOrWhiteSpace(d.PosicionArancelaria) ? null : d.PosicionArancelaria.Trim();
        if (d.Proveedores is not null)
        {
            a.Proveedores.RemoveAll(v => d.Proveedores.All(p => p.ProveedorId != v.ProveedorId));
            foreach (var p in d.Proveedores)
            {
                var vinculo = a.Proveedores.FirstOrDefault(v => v.ProveedorId == p.ProveedorId);
                if (vinculo is null)
                {
                    a.Proveedores.Add(vinculo = new ArticuloProveedor { ProveedorId = p.ProveedorId });
                }

                vinculo.CodigoArticulo = string.IsNullOrWhiteSpace(p.CodigoArticulo) ? null : p.CodigoArticulo.Trim();
                vinculo.PonerPrecio(p.Precio, Enum.Parse<Moneda>(p.MonedaPrecio), DateOnly.FromDateTime(DateTime.Today));
            }
        }

        var alternativos = (d.CodigosAlternativos ?? [])
            .Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // Se reemplaza la lista solo si cambió, para que la auditoría no registre cambios que no hubo.
        if (!alternativos.SequenceEqual(a.CodigosAlternativos))
        {
            a.CodigosAlternativos = alternativos;
        }
    }

    public static PreciosDto Precios(Articulo a, TablaPrecios tabla) => new(
        tabla.Margen(a, ListaPrecio.Publico),
        tabla.PrecioNeto(a, ListaPrecio.Publico),
        tabla.PrecioFinal(a, ListaPrecio.Publico),
        tabla.Margen(a, ListaPrecio.Mayorista),
        tabla.PrecioNeto(a, ListaPrecio.Mayorista),
        tabla.PrecioFinal(a, ListaPrecio.Mayorista),
        tabla.Margen(a, ListaPrecio.Mecanicos),
        tabla.PrecioNeto(a, ListaPrecio.Mecanicos),
        tabla.PrecioFinal(a, ListaPrecio.Mecanicos));

    private async Task<ArticuloDto> FichaAsync(Articulo articulo, CancellationToken ct = default) =>
        ADto(articulo, await precios.ObtenerAsync(ct)) with { Proveedores = (await contexto.ProveedoresDeAsync([articulo.Id], ct))[articulo.Id].ToList() };

    private static ArticuloDto ADto(Articulo a, TablaPrecios tabla) => new(
        a.Id, a.Codigo, a.Descripcion, a.RubroId, a.FamiliaId, a.MarcaId,
        a.MonedaCosto.ToString(), a.Costo, a.MargenPublico, a.MargenMayorista, a.AlicuotaIva.ToString(),
        a.CodigoBarras, a.CodigosAlternativos, a.Aplicaciones, a.StockMinimo, a.Observaciones, a.Activo,
        Precios(a, tabla), tabla.CotizacionDolar == 0 ? null : tabla.CotizacionDolar,
        a.CreadoEn, a.CostoModificadoEn, a.PermiteStockNegativo, a.PublicarWeb, a.DestacadoWeb, a.DescripcionWeb, a.Ubicacion, a.MargenMecanicos,
        a.DescuentoMaximoPublico, a.DescuentoMaximoMayorista, a.DescuentoMaximoMecanicos, a.CostoPromedio,
        a.ImpuestoInterno, a.GarantiaMeses, a.StockOptimo, a.StockMaximo, a.PosicionArancelaria, TieneFoto: a.FotoCargadaEn is not null);

    /// <summary>Solo acepta el nombre exacto: Enum.TryParse aceptaría también números como "27".</summary>
    private static bool EsNombreDe<T>(string? valor) where T : struct, Enum => Enum.GetNames<T>().Contains(valor);

    private static string EscaparLike(string texto) =>
        texto.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}

/// <summary>Las partes de la ficha de un artículo que se habilitan por separado en los roles.</summary>
public sealed record PartesArticulo(bool Datos, bool Ubicacion, bool Precios)
{
    public static PartesArticulo Todas { get; } = new(true, true, true);
}
