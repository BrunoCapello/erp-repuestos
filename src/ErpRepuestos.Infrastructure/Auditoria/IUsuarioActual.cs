namespace ErpRepuestos.Infrastructure.Auditoria;

/// <summary>Dice quién está haciendo la operación, para dejarlo en la auditoría.</summary>
public interface IUsuarioActual
{
    string Nombre { get; }
}

/// <summary>Para procesos sin usuario (migraciones, datos iniciales, tareas automáticas).</summary>
public sealed class UsuarioSistema : IUsuarioActual
{
    public string Nombre => "sistema";
}
