using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Migracion;

public sealed record BancoOrigen(string Codigo, string Nombre);

public sealed record SucursalOrigen(string CodigoBanco, string Codigo, string Nombre, string? Direccion, string? Telefono);

/// <summary>Una cuenta propia, de las que se usan para transferencias y cheques.</summary>
public sealed record CuentaOrigen(string CodigoBanco, string? CodigoSucursal, string Numero, string? Denominacion, string? Cbu, bool EnDolares, bool EmiteCheques);

public sealed record BancosOrigen(IReadOnlyList<BancoOrigen> Bancos, IReadOnlyList<SucursalOrigen> Sucursales, IReadOnlyList<CuentaOrigen>? Cuentas = null);

public sealed record InformeBancos(int BancosNuevos, int BancosYaCargados, int SucursalesNuevas, int SucursalesYaCargadas, IReadOnlyList<string> Avisos, bool Simulado,
    int CuentasNuevas = 0, int CuentasYaCargadas = 0);

/// <summary>
/// Agrega los bancos, las sucursales y las cuentas propias del sistema anterior que falten. Lo que ya está cargado no se cambia: el banco se
/// reconoce por el número (o por el nombre, si no lo tenía), la sucursal por su número dentro del banco y la cuenta por el suyo.
/// </summary>
public sealed class ServicioMigracionBancos(ErpDbContext contexto)
{
    public async Task<InformeBancos> ImportarAsync(BancosOrigen origen, bool simular, CancellationToken ct = default)
    {
        var avisos = new List<string>();
        var cargados = await contexto.TablasAuxiliares.Where(t => t.Tipo == TipoTabla.Banco).ToListAsync(ct);
        var porCodigo = cargados.Where(b => b.Codigo is not null).DistinctBy(b => b.Codigo).ToDictionary(b => b.Codigo!);
        var porNombre = cargados.ToDictionary(b => b.Nombre, StringComparer.OrdinalIgnoreCase);
        int bancosNuevos = 0, bancosIguales = 0;
        foreach (var o in origen.Bancos)
        {
            if (NumeroCheque.Codigo(o.Codigo) is not { } codigo || Recortar(o.Nombre, ItemTabla.LargoNombre) is not { } nombre)
            {
                avisos.Add($"Se salteó el banco \"{o.Codigo}\" \"{o.Nombre}\": le falta el número o el nombre.");
                continue;
            }

            if (porCodigo.ContainsKey(codigo))
            {
                bancosIguales++;
                continue;
            }

            if (porNombre.TryGetValue(nombre, out var banco) && banco.Codigo is null)
            {
                banco.Codigo = codigo;
                bancosIguales++;
            }
            else
            {
                // El mismo nombre con dos números (bancos que se fusionaron): se distinguen por el número.
                nombre = banco is null ? nombre : $"{Recortar(nombre, ItemTabla.LargoNombre - 6)} ({codigo})";
                banco = new ItemTabla { Tipo = TipoTabla.Banco, Codigo = codigo, Nombre = nombre };
                contexto.TablasAuxiliares.Add(banco);
                porNombre[nombre] = banco;
                bancosNuevos++;
            }

            porCodigo[codigo] = banco;
        }

        var sucursales = (await contexto.SucursalesBancos.Select(s => new { s.BancoId, s.Codigo }).ToListAsync(ct)).Select(s => (s.BancoId, s.Codigo)).ToHashSet();
        int nuevas = 0, iguales = 0, sinBanco = 0, invalidas = 0;
        foreach (var o in origen.Sucursales)
        {
            if (NumeroCheque.Codigo(o.CodigoBanco) is not { } codigoBanco || !porCodigo.TryGetValue(codigoBanco, out var banco))
            {
                sinBanco++;
            }
            else if (NumeroCheque.Codigo(o.Codigo) is not { } codigo || Recortar(o.Nombre, 100) is not { } nombre)
            {
                invalidas++;
            }
            else if (!sucursales.Add((banco.Id, codigo)))
            {
                iguales++;
            }
            else
            {
                contexto.SucursalesBancos.Add(new SucursalBanco
                {
                    BancoId = banco.Id, Codigo = codigo, Nombre = nombre, Direccion = Recortar(o.Direccion, 200), Telefono = Recortar(o.Telefono, 100),
                });
                nuevas++;
            }
        }

        if (sinBanco > 0)
        {
            avisos.Add($"Se saltearon {sinBanco} sucursales de bancos que no existen en el origen.");
        }

        if (invalidas > 0)
        {
            avisos.Add($"Se saltearon {invalidas} sucursales sin número o sin nombre.");
        }

        var (cuentasNuevas, cuentasIguales) = await CuentasAsync(origen, porCodigo, avisos, ct);
        if (!simular)
        {
            await contexto.SaveChangesAsync(ct);
        }

        contexto.ChangeTracker.Clear();
        return new InformeBancos(bancosNuevos, bancosIguales, nuevas, iguales, avisos, simular, cuentasNuevas, cuentasIguales);
    }

    private async Task<(int Nuevas, int Iguales)> CuentasAsync(BancosOrigen origen, Dictionary<string, ItemTabla> bancos, List<string> avisos, CancellationToken ct)
    {
        var cargadas = await contexto.CuentasBancarias.AsNoTracking().Select(c => new { c.Numero, c.Nombre }).ToListAsync(ct);
        var numeros = cargadas.Select(c => SoloCifras(c.Numero)).ToHashSet();
        var nombres = cargadas.Select(c => c.Nombre).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int nuevas = 0, iguales = 0;
        foreach (var o in origen.Cuentas ?? [])
        {
            if (Recortar(o.Numero, 50) is not { } numero || NumeroCheque.Codigo(o.CodigoBanco) is not { } codigo || !bancos.TryGetValue(codigo, out var banco))
            {
                avisos.Add("Se salteó una cuenta sin número o de un banco que no existe en el origen.");
                continue;
            }

            if (!numeros.Add(SoloCifras(numero)))
            {
                iguales++;
                continue;
            }

            // El nombre es lo que se escribe al cobrar: el del banco, y si ya hay otra del mismo banco, con el número.
            var nombre = Recortar(o.Denominacion, 100) ?? banco.Nombre;
            nombre = nombres.Add(nombre) ? nombre : $"{Recortar(nombre, 49)} {numero}";
            nombres.Add(nombre);
            var sucursal = NumeroCheque.Codigo(o.CodigoSucursal ?? "") is { } s
                ? origen.Sucursales.FirstOrDefault(x => NumeroCheque.Codigo(x.CodigoBanco) == codigo && NumeroCheque.Codigo(x.Codigo) == s)?.Nombre : null;
            contexto.CuentasBancarias.Add(new CuentaBancaria
            {
                Banco = banco.Nombre, Sucursal = Recortar(sucursal, 100), Numero = numero, Nombre = nombre, Cbu = Recortar(o.Cbu, 50),
                Moneda = o.EnDolares ? Moneda.Dolares : Moneda.Pesos, EmiteCheques = o.EmiteCheques,
            });
            nuevas++;
        }

        return (nuevas, iguales);
    }

    private static string SoloCifras(string numero) => new(numero.Where(char.IsAsciiDigit).ToArray());

    private static string? Recortar(string? texto, int largo)
    {
        var t = string.Join(' ', (texto ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length == 0 ? null : t.Length > largo ? t[..largo].TrimEnd() : t;
    }
}
