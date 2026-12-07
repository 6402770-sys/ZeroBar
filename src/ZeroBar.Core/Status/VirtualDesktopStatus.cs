using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Un escritorio virtual: su id (el GUID de Windows; <see cref="Guid.Empty"/> si no se conoce) y el nombre que le puso el usuario (null = sin nombre).</summary>
public sealed record VirtualDesktopEntry(Guid Id, string? Name);

/// <summary>Qué puede hacer el widget con los escritorios.</summary>
public enum VirtualDesktopControl
{
    /// <summary>Todavía se está probando la API interna: se muestra el estado, sin acciones.</summary>
    Probing,
    /// <summary>La API interna anda en este build: cambiar, crear, eliminar y renombrar.</summary>
    Full,
    /// <summary>Solo lectura: el estado sale del registro y el clic abre la Vista de tareas.</summary>
    ReadOnly,
}

/// <summary>Por qué falló la prueba de la API interna (<see cref="None"/> = anduvo).</summary>
public enum VirtualDesktopProbeFailure
{
    None,
    /// <summary>No hay una distribución conocida para este build de Windows.</summary>
    NoLayoutForBuild,
    /// <summary>No se pudo crear el ImmersiveShell del Explorador (no está corriendo o se está reiniciando).</summary>
    ShellUnavailable,
    /// <summary>El Explorador no da ninguna de las interfaces conocidas para este build.</summary>
    InterfaceMissing,
    /// <summary>Una llamada de verificación devolvió error.</summary>
    CallFailed,
    /// <summary>Lo que dice la API no coincide con el registro (cantidad, orden o actual).</summary>
    Disagrees,
    /// <summary>El Explorador no respondió a tiempo.</summary>
    TimedOut,
}

/// <summary>Estado del widget de escritorios: la lista en orden, cuál es el actual y qué se puede hacer.</summary>
public sealed class VirtualDesktopSnapshot : IEquatable<VirtualDesktopSnapshot>
{
    public VirtualDesktopSnapshot(IReadOnlyList<VirtualDesktopEntry> desktops, int currentIndex, VirtualDesktopControl control)
    {
        Desktops = desktops.Count == 0 ? [new VirtualDesktopEntry(Guid.Empty, null)] : desktops;
        CurrentIndex = Math.Clamp(currentIndex, 0, Desktops.Count - 1);
        Control = control;
    }

    /// <summary>Un solo escritorio sin datos (lo que se muestra si el registro no se pudo leer).</summary>
    public static VirtualDesktopSnapshot Single { get; } = new([], 0, VirtualDesktopControl.Probing);

    /// <summary>Siempre al menos uno.</summary>
    public IReadOnlyList<VirtualDesktopEntry> Desktops { get; }

    public int CurrentIndex { get; }

    public VirtualDesktopControl Control { get; }

    public int Count => Desktops.Count;

    public bool CanControl => Control == VirtualDesktopControl.Full;

    public VirtualDesktopSnapshot WithControl(VirtualDesktopControl control) => control == Control ? this : new(Desktops, CurrentIndex, control);

    public bool Equals(VirtualDesktopSnapshot? other) =>
        other is not null && CurrentIndex == other.CurrentIndex && Control == other.Control && Desktops.SequenceEqual(other.Desktops);

    public override bool Equals(object? obj) => Equals(obj as VirtualDesktopSnapshot);

    public override int GetHashCode() => HashCode.Combine(Count, CurrentIndex, Control);
}

/// <summary>Lo que hay en el registro (<c>HKCU\...\Explorer\VirtualDesktops</c>): los ids en orden (vacío si Windows nunca tuvo más de uno) y el actual.</summary>
public sealed record VirtualDesktopRegistryState(IReadOnlyList<Guid> Ids, Guid? Current)
{
    public static VirtualDesktopRegistryState Empty { get; } = new([], null);
}

/// <summary>Reglas puras del widget de escritorios virtuales (T15c).</summary>
public static class VirtualDesktopRules
{
    /// <summary><c>VirtualDesktopIDs</c>: GUIDs de 16 bytes concatenados. Un resto incompleto al final se ignora; null o vacío da una lista vacía.</summary>
    public static IReadOnlyList<Guid> ParseIds(byte[]? blob)
    {
        if (blob is null || blob.Length < 16) return [];
        var ids = new List<Guid>(blob.Length / 16);
        for (int i = 0; i + 16 <= blob.Length; i += 16) ids.Add(new Guid(blob.AsSpan(i, 16)));
        return ids;
    }

    /// <summary><c>CurrentVirtualDesktop</c>: un GUID binario de 16 bytes; cualquier otra cosa (o el GUID vacío) da null.</summary>
    public static Guid? ParseGuid(object? value) =>
        value is byte[] { Length: 16 } bytes && new Guid(bytes) is var g && g != Guid.Empty ? g : null;

    /// <summary>
    /// Arma el estado a partir del registro. Sin ids (Windows no los escribe hasta que hay un segundo escritorio) es un solo escritorio, el
    /// actual si se conoce. El actual que no está en la lista (registro a medio escribir) cuenta como el primero.
    /// </summary>
    public static VirtualDesktopSnapshot Resolve(VirtualDesktopRegistryState state, Func<Guid, string?> nameOf, VirtualDesktopControl control)
    {
        if (state.Ids.Count == 0)
        {
            Guid id = state.Current ?? Guid.Empty;
            return new([new VirtualDesktopEntry(id, id == Guid.Empty ? null : Clean(nameOf(id)))], 0, control);
        }
        var desktops = state.Ids.Select(id => new VirtualDesktopEntry(id, Clean(nameOf(id)))).ToList();
        return new(desktops, CurrentIndex(state), control);
    }

    /// <summary>Índice del actual en la lista del registro; 0 si no está o no se sabe.</summary>
    public static int CurrentIndex(VirtualDesktopRegistryState state)
    {
        if (state.Current is not { } current) return 0;
        for (int i = 0; i < state.Ids.Count; i++)
            if (state.Ids[i] == current) return i;
        return 0;
    }

    private static string? Clean(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    /// <summary>
    /// La prueba de la API interna: lo que contestó (cantidad, ids en orden y actual) tiene que ser coherente y coincidir con el registro.
    /// Con el registro sin ids solo puede haber un escritorio; si el registro sabe el actual, tiene que ser el mismo.
    /// </summary>
    public static bool ComAgrees(VirtualDesktopRegistryState registry, int comCount, IReadOnlyList<Guid> comIds, Guid comCurrent)
    {
        if (comCount < 1 || comIds.Count != comCount || comCurrent == Guid.Empty || !comIds.Contains(comCurrent)) return false;
        if (registry.Ids.Count == 0) return comCount == 1 && (registry.Current is null || registry.Current == comCurrent);
        return registry.Ids.SequenceEqual(comIds) && (registry.Current is null || registry.Current == comCurrent);
    }

    /// <summary>Qué permite el resultado de la prueba: todo si anduvo, solo lectura si no.</summary>
    public static VirtualDesktopControl ControlFor(VirtualDesktopProbeFailure failure) =>
        failure == VirtualDesktopProbeFailure.None ? VirtualDesktopControl.Full : VirtualDesktopControl.ReadOnly;

    /// <summary>
    /// ¿Vale la pena volver a probar más tarde (con el próximo cambio)? Sí si el Explorador no estaba, no contestó, falló una llamada o el
    /// registro estaba a medio escribir; no si este build no tiene una distribución conocida o no da la interfaz.
    /// </summary>
    public static bool IsTransient(VirtualDesktopProbeFailure failure) => failure is VirtualDesktopProbeFailure.ShellUnavailable
        or VirtualDesktopProbeFailure.CallFailed or VirtualDesktopProbeFailure.Disagrees or VirtualDesktopProbeFailure.TimedOut;

    /// <summary>Texto del log (en castellano, como el resto del log).</summary>
    public static string Describe(VirtualDesktopProbeFailure failure) => failure switch
    {
        VirtualDesktopProbeFailure.None => "API interna disponible",
        VirtualDesktopProbeFailure.NoLayoutForBuild => "no hay una distribución conocida de la API interna para este build de Windows",
        VirtualDesktopProbeFailure.ShellUnavailable => "no se pudo crear el ImmersiveShell del Explorador",
        VirtualDesktopProbeFailure.InterfaceMissing => "el Explorador no da ninguna interfaz conocida de IVirtualDesktopManagerInternal",
        VirtualDesktopProbeFailure.CallFailed => "falló una llamada de verificación de la API interna",
        VirtualDesktopProbeFailure.Disagrees => "la API interna no coincide con el registro",
        VirtualDesktopProbeFailure.TimedOut => "el Explorador no respondió a tiempo",
        _ => failure.ToString(),
    };

    /// <summary>
    /// Rueda: <paramref name="notches"/> muescas (positivas = hacia arriba) mueven al anterior, negativas al siguiente, sin dar la vuelta.
    /// </summary>
    public static int WheelTarget(int current, int count, int notches) =>
        count <= 0 ? 0 : Math.Clamp(current - notches, 0, count - 1);

    /// <summary>Se puede eliminar un escritorio solo si queda otro.</summary>
    public static bool CanRemove(int count) => count > 1;

    /// <summary>
    /// A dónde van las ventanas del escritorio que se elimina: el vecino de la izquierda, o el de la derecha si es el primero
    /// (como Windows). -1 si no se puede eliminar o el índice no existe.
    /// </summary>
    public static int RemoveFallbackIndex(int index, int count)
    {
        if (!CanRemove(count) || index < 0 || index >= count) return -1;
        return index > 0 ? index - 1 : 1;
    }

    /// <summary>Nombre que se le manda a Windows al renombrar: sin espacios de los bordes; vacío = volver al nombre por defecto.</summary>
    public static string CleanNewName(string? name) => (name ?? "").Trim();
}

/// <summary>Glifos y textos del widget de escritorios virtuales (puros).</summary>
public static class VirtualDesktopText
{
    /// <summary>Segoe Fluent Icons: E8A9 ViewAll (catálogo; E7C4 TaskView ya es el de Tareas y los glifos del catálogo son únicos).</summary>
    public const string Glyph = "";

    /// <summary>Segoe Fluent Icons: E710 Add (botón de nuevo escritorio).</summary>
    public const string AddGlyph = "";

    /// <summary>"Escritorio 2" / "Desktop 2" (Windows usa ese nombre cuando el usuario no puso uno).</summary>
    public static string DefaultName(int index, Lang lang) => (lang == Lang.En ? "Desktop " : "Escritorio ") + (index + 1);

    /// <summary>El nombre que puso el usuario o el de por defecto.</summary>
    public static string DisplayName(VirtualDesktopEntry entry, int index, Lang lang) =>
        string.IsNullOrWhiteSpace(entry.Name) ? DefaultName(index, lang) : entry.Name.Trim();

    /// <summary>Número de la píldora (1..N).</summary>
    public static string Number(int index) => (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
