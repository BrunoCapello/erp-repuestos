using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Configuracion;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Tesoreria;

/// <summary>Las sucursales de los bancos y el alta rápida de un banco al cargar un cheque.</summary>
public sealed class ServicioSucursales(ErpDbContext contexto, ServicioTablas tablas)
{
    public async Task<IReadOnlyList<SucursalBancoDto>> ListarAsync(Guid bancoId, bool inactivas, CancellationToken ct = default) =>
        (await contexto.SucursalesBancos.AsNoTracking().Where(s => s.BancoId == bancoId && (inactivas || s.Activo)).OrderBy(s => s.Codigo).ToListAsync(ct))
            .Select(ADto).ToList();

    /// <param name="id">null: una nueva.</param>
    public async Task<Resultado<SucursalBancoDto>> GuardarAsync(Guid bancoId, Guid? id, GuardarSucursalBancoDto d, CancellationToken ct = default)
    {
        static Resultado<SucursalBancoDto> Mal(string campo, string mensaje) => Resultado<SucursalBancoDto>.Invalido(campo, mensaje);

        if (!await contexto.TablasAuxiliares.AnyAsync(b => b.Id == bancoId && b.Tipo == TipoTabla.Banco, ct))
        {
            return Mal("bancoId", "Elegí el banco.");
        }

        if (NumeroCheque.Codigo(d.Codigo) is not { } codigo)
        {
            return Mal("codigo", "El número de la sucursal tiene hasta 3 cifras.");
        }

        if (LectorPagos.Texto(d.Nombre, 100) is not { } nombre)
        {
            return Mal("nombre", "Cargá el nombre de la sucursal.");
        }

        if (await contexto.SucursalesBancos.AsNoTracking().FirstOrDefaultAsync(s => s.BancoId == bancoId && s.Codigo == codigo && s.Id != id, ct) is { } otra)
        {
            return Mal("codigo", $"La sucursal {codigo} ya es \"{otra.Nombre}\"{(otra.Activo ? "" : " (eliminada: se puede reactivar)")}.");
        }

        SucursalBanco? sucursal;
        if (id is null)
        {
            sucursal = new SucursalBanco { BancoId = bancoId, Codigo = codigo, Nombre = nombre };
            contexto.SucursalesBancos.Add(sucursal);
        }
        else if ((sucursal = await contexto.SucursalesBancos.FirstOrDefaultAsync(s => s.Id == id && s.BancoId == bancoId, ct)) is null)
        {
            return Resultado<SucursalBancoDto>.NoEncontrado();
        }

        (sucursal.Codigo, sucursal.Nombre) = (codigo, nombre);
        sucursal.Direccion = LectorPagos.Texto(d.Direccion, 200);
        sucursal.Telefono = LectorPagos.Texto(d.Telefono, 100);
        if (d.Activa)
        {
            sucursal.Reactivar();
        }
        else
        {
            sucursal.DarDeBaja();
        }

        await contexto.SaveChangesAsync(ct);
        return Resultado<SucursalBancoDto>.Ok(ADto(sucursal));
    }

    /// <summary>Agrega el banco si no está (se busca por número y por nombre) y la sucursal, si se cargó. Las dos cosas o ninguna.</summary>
    public async Task<Resultado<BancoAgregadoDto>> AgregarAsync(AgregarBancoDto d, CancellationToken ct = default)
    {
        var codigo = NumeroCheque.Codigo(d.CodigoBanco);
        var nombre = LectorPagos.Texto(d.Banco, ItemTabla.LargoNombre);
        if (codigo is null)
        {
            return Resultado<BancoAgregadoDto>.Invalido("codigoBanco", "Cargá el número del banco: son las 3 primeras cifras del cheque.");
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        var banco = await contexto.TablasAuxiliares.FirstOrDefaultAsync(b => b.Tipo == TipoTabla.Banco && b.Codigo == codigo, ct);
        if (banco is null && nombre?.ToLower() is { } minusculas)
        {
            // Estaba cargado sin número: se le pone.
            banco = await contexto.TablasAuxiliares.FirstOrDefaultAsync(b => b.Tipo == TipoTabla.Banco && b.Codigo == null && b.Nombre.ToLower() == minusculas, ct);
            if (banco is not null)
            {
                banco.Codigo = codigo;
            }
        }

        ItemTablaDto dto;
        if (banco is null)
        {
            var nuevo = await tablas.CrearAsync(TipoTabla.Banco, new GuardarItemTablaDto(codigo, nombre ?? ""), ct);
            if (nuevo.Valor is null)
            {
                return Resultado<BancoAgregadoDto>.Invalido(nuevo.Errores.First().Key, nuevo.Errores.First().Value[0]);
            }

            dto = nuevo.Valor;
        }
        else
        {
            banco.Reactivar();
            await contexto.SaveChangesAsync(ct);
            dto = new ItemTablaDto(banco.Id, banco.Tipo.ToString(), banco.Codigo, banco.Nombre, banco.PorDefecto, banco.Activo);
        }

        SucursalBancoDto? sucursal = null;
        if (!string.IsNullOrWhiteSpace(d.CodigoSucursal) || !string.IsNullOrWhiteSpace(d.Sucursal))
        {
            var guardada = await GuardarAsync(dto.Id, null, new GuardarSucursalBancoDto(d.CodigoSucursal ?? "", d.Sucursal ?? ""), ct);
            if (guardada.Valor is null)
            {
                return Resultado<BancoAgregadoDto>.Invalido(guardada.Errores.First().Key, guardada.Errores.First().Value[0]);
            }

            sucursal = guardada.Valor;
        }

        await transaccion.CommitAsync(ct);
        return Resultado<BancoAgregadoDto>.Ok(new BancoAgregadoDto(dto, sucursal));
    }

    private static SucursalBancoDto ADto(SucursalBanco s) => new(s.Id, s.BancoId, s.Codigo, s.Nombre, s.Direccion, s.Telefono, s.Activo);
}
