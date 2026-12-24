using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Lo que respondió el servidor al guardar, dar de baja o reactivar.</summary>
/// <param name="Aplicar">Deja la lista y la ficha como quedaron.</param>
public sealed record Enviado(string? Error, Func<Task>? Aplicar = null, string? Mensaje = null)
{
    public static Enviado De<T>(ResultadoApi<T> r, Action<T> aplicar, string mensaje) => De(r, v =>
    {
        aplicar(v);
        return Task.CompletedTask;
    }, mensaje);

    public static Enviado De<T>(ResultadoApi<T> r, Func<T, Task> aplicar, string mensaje) =>
        r.Correcto ? new(null, () => aplicar(r.Valor!), mensaje) : new(r.Error);
}

/// <summary>
/// Lo común a todas las pantallas de alta, baja y modificación, para que se usen igual: arriba Nuevo, Eliminar y Actualizar;
/// a la izquierda la lista; a la derecha la ficha, que se escribe directo, con Guardar, Cancelar y Eliminar al pie.
/// No hay que apretar "editar": al cambiar un dato se habilita Guardar y la lista espera a que se guarde o se cancele.
/// </summary>
public abstract partial class AbmViewModel(string titulo, string descripcion, bool puedeEditar = true) : PestanaViewModel(titulo, descripcion)
{
    private bool cargando;

    /// <summary>Lo que tenía la ficha al mostrarla. Si vuelve a quedar igual, no hay nada que guardar.</summary>
    private string? original;

    /// <summary>Hay algo sin guardar, o se está cargando uno nuevo.</summary>
    [ObservableProperty]
    private bool editando;

    [ObservableProperty]
    private bool esNuevo;

    [ObservableProperty]
    private bool ocupado;

    /// <summary>Se tocó Eliminar y se espera la confirmación.</summary>
    [ObservableProperty]
    private bool confirmando;

    [ObservableProperty]
    private string? mensaje;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private bool mostrarInactivos;

    [ObservableProperty]
    private string busqueda = "";

    // ---------- Lo que define cada pantalla ----------

    /// <summary>Los datos de la ficha, como se mandan a guardar. Sirve para saber si se cambió algo.</summary>
    protected abstract object? Datos { get; }

    protected abstract bool HayElegido { get; }

    protected abstract bool ElegidoActivo { get; }

    /// <summary>Uno que se muestra pero no se toca, como el rol Administrador.</summary>
    protected virtual bool ElegidoProtegido => false;

    /// <summary>Suelta el elegido y deja la ficha vacía.</summary>
    protected abstract void Vaciar();

    /// <summary>Vuelve a mostrar los datos guardados del elegido.</summary>
    protected abstract void Restaurar();

    /// <summary>Vuelve al último que estaba elegido o, si ya no está en la lista, al primero.</summary>
    protected abstract void VolverALaLista();

    /// <summary>Al volver a la pestaña la lista se arma de nuevo, sin ningún elegido.</summary>
    public void AlMostrar()
    {
        if (!HayElegido && !Editando && !Ocupado)
        {
            VolverALaLista();
        }
    }

    /// <summary>Lo que falta para poder guardar. null: nada.</summary>
    protected virtual string? Revisar() => null;

    protected abstract Task<Enviado> EnviarAsync();

    protected abstract Task<Enviado> CambiarActivoAsync(bool activo);

    protected abstract Task RecargarAsync();

    /// <summary>Cambió qué hay que mostrar en la lista.</summary>
    protected abstract void Filtrado();

    /// <summary>Se está escribiendo en Buscar. Las listas que se piden al servidor esperan el Enter.</summary>
    protected virtual void Buscando() => Filtrado();

    partial void OnBusquedaChanged(string value) => Buscando();

    partial void OnMostrarInactivosChanged(bool value) => Filtrado();

    public abstract string TituloFicha { get; }

    /// <summary>"Nuevo usuario", "Nueva cuenta"...</summary>
    public abstract string TextoNuevo { get; }

    public virtual string PreguntaEliminar => $"¿Eliminar {TituloFicha}? Deja de aparecer, pero no se pierde su historia y se puede reactivar.";

    /// <summary>El nombre del botón de baja.</summary>
    public virtual string TextoEliminar => "Eliminar";

    public virtual string TextoConfirmar => "Sí, eliminar";

    /// <summary>Al preguntar, el foco va al Sí: Enter confirma y Esc es No.</summary>
    public virtual bool EnfocaConfirmar => false;

    public virtual string AyudaBusqueda => "Buscar";

    /// <summary>Se busca acá arriba. Las pantallas con muchos filtros traen los suyos.</summary>
    public virtual bool BuscaArriba => true;

    /// <summary>Lo que se elimina queda de baja y se puede volver a ver.</summary>
    public virtual bool TieneBajas => true;

    // ---------- Estado de la ficha ----------

    public bool PuedeEditar { get; } = puedeEditar;

    /// <summary>Puede agregar y eliminar, no solo cambiar.</summary>
    public virtual bool PuedeCrear => PuedeEditar;

    /// <summary>Se puede escribir en la ficha.</summary>
    public bool Habilitada => PuedeEditar && (EsNuevo || (HayElegido && !ElegidoProtegido));

    public bool Bloqueada => !Habilitada;

    /// <summary>La lista se puede recorrer.</summary>
    public bool SinCambios => !Editando;

    public bool VeEliminar => PuedeCrear && !EsNuevo && HayElegido && ElegidoActivo && !ElegidoProtegido;

    public bool VeReactivar => PuedeCrear && !EsNuevo && HayElegido && !ElegidoActivo;

    /// <summary>Llena la ficha sin que cuente como un cambio de la persona.</summary>
    protected void Cargar(Action llenar)
    {
        var anidado = cargando; // al llenar puede cambiar el elegido, que también llena la ficha
        cargando = true;
        try
        {
            llenar();
        }
        finally
        {
            cargando = anidado;
        }

        if (anidado)
        {
            return;
        }

        original = Huella();
        Confirmando = false;
        Editando = EsNuevo;
        Avisar();
    }

    /// <summary>Algo de la ficha que no es una propiedad (una casilla, un renglón) y también puede cambiar.</summary>
    protected void Vigilar(INotifyPropertyChanged parte) => parte.PropertyChanged += (_, _) => Comparar();

    protected void Comparar()
    {
        if (!cargando && !EsNuevo && !Ocupado && Habilitada && original is not null)
        {
            Editando = Huella() != original;
        }
    }

    private string Huella() => JsonSerializer.Serialize(Datos, Opciones);

    private static readonly JsonSerializerOptions Opciones = new() { Converters = { new SinCerosDeMas(), new VacioEsNada() } };

    /// <summary>10,00 y 10 son lo mismo: volver a escribirlo no es un cambio.</summary>
    private sealed class SinCerosDeMas : JsonConverter<decimal>
    {
        public override decimal Read(ref Utf8JsonReader reader, Type tipo, JsonSerializerOptions opciones) => reader.GetDecimal();

        public override void Write(Utf8JsonWriter writer, decimal valor, JsonSerializerOptions opciones) => writer.WriteNumberValue(valor / 1.0000000000m);
    }

    /// <summary>Un texto vacío y uno sin cargar tampoco se distinguen, ni un espacio de más al final.</summary>
    private sealed class VacioEsNada : JsonConverter<string>
    {
        public override bool HandleNull => true;

        public override string? Read(ref Utf8JsonReader reader, Type tipo, JsonSerializerOptions opciones) => reader.GetString();

        public override void Write(Utf8JsonWriter writer, string? valor, JsonSerializerOptions opciones) => writer.WriteStringValue((valor ?? "").Trim());
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(Editando) or nameof(EsNuevo) or nameof(Ocupado))
        {
            Avisar();
        }
        else if (e.PropertyName is not (nameof(Habilitada) or nameof(Bloqueada) or nameof(SinCambios) or nameof(VeEliminar) or nameof(VeReactivar)
            or nameof(TituloFicha) or nameof(PreguntaEliminar) or nameof(Error) or nameof(Mensaje) or nameof(Confirmando)))
        {
            Comparar();
        }
    }

    /// <summary>Cambió qué se puede hacer: lo miran los botones y los campos.</summary>
    protected virtual void Avisar()
    {
        foreach (var nombre in new[] { nameof(Habilitada), nameof(Bloqueada), nameof(SinCambios), nameof(VeEliminar), nameof(VeReactivar), nameof(TituloFicha), nameof(PreguntaEliminar) })
        {
            OnPropertyChanged(nombre);
        }

        NuevoCommand.NotifyCanExecuteChanged();
        GuardarCommand.NotifyCanExecuteChanged();
        CancelarCommand.NotifyCanExecuteChanged();
        EliminarCommand.NotifyCanExecuteChanged();
        ReactivarCommand.NotifyCanExecuteChanged();
        ActualizarCommand.NotifyCanExecuteChanged();
    }

    protected void Limpiar() => (Error, Mensaje, Confirmando) = (null, null, false);

    // ---------- Botones ----------

    [RelayCommand(CanExecute = nameof(PuedeNuevo))]
    private void Nuevo()
    {
        Limpiar();
        EsNuevo = true;
        Cargar(Vaciar);
    }

    private bool PuedeNuevo() => PuedeCrear && !Editando && !Ocupado;

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        Limpiar();
        if (Revisar() is { } falta)
        {
            Error = falta;
            return;
        }

        await MandarAsync(EnviarAsync, alGuardar: true);
    }

    private bool PuedeGuardar() => Editando && !Ocupado;

    [RelayCommand(CanExecute = nameof(Editando))]
    private void Cancelar()
    {
        Limpiar();
        EsNuevo = false;
        Editando = false;
        Cargar(() =>
        {
            if (!HayElegido)
            {
                VolverALaLista();
            }

            Restaurar();
        });
    }

    /// <summary>Primero pregunta; <see cref="ConfirmarCommand"/> lo hace.</summary>
    [RelayCommand(CanExecute = nameof(PuedeEliminar))]
    private void Eliminar()
    {
        Limpiar();
        Confirmando = true;
    }

    private bool PuedeEliminar() => VeEliminar && !Editando && !Ocupado;

    [RelayCommand]
    private Task ConfirmarAsync()
    {
        Limpiar();
        return MandarAsync(() => CambiarActivoAsync(false), alGuardar: false);
    }

    [RelayCommand]
    private void NoEliminar() => Confirmando = false;

    [RelayCommand(CanExecute = nameof(PuedeReactivar))]
    private Task ReactivarAsync()
    {
        Limpiar();
        return MandarAsync(() => CambiarActivoAsync(true), alGuardar: false);
    }

    private bool PuedeReactivar() => VeReactivar && !Editando && !Ocupado;

    [RelayCommand(CanExecute = nameof(PuedeActualizar))]
    public Task ActualizarAsync()
    {
        Limpiar();
        return OcuparAsync(RecargarAsync);
    }

    private int pendientes;

    /// <summary>Con dos pedidos a la vez, la pantalla se libera recién cuando terminan los dos.</summary>
    protected async Task OcuparAsync(Func<Task> tarea)
    {
        Interlocked.Increment(ref pendientes);
        Ocupado = true;
        try
        {
            await tarea();
        }
        finally
        {
            Ocupado = Interlocked.Decrement(ref pendientes) > 0;
        }
    }

    private bool PuedeActualizar() => !Ocupado && !Editando;

    protected Task MandarAsync(Func<Task<Enviado>> pedido, bool alGuardar) => OcuparAsync(async () =>
    {
        var r = await pedido();
        if (r.Error is not null)
        {
            Error = r.Error;
            return;
        }

        if (alGuardar)
        {
            EsNuevo = false;
            Editando = false;
        }

        await r.Aplicar!();
        Mensaje = r.Mensaje;
    });
}
