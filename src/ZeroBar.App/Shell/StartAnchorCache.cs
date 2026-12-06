using ZeroBar.Core.Ipc;

namespace ZeroBar.App.Shell;

/// <summary>
/// Último punto de anclaje del Inicio (el que calcularía el clic del botón Zero), para que el hilo del pipe <c>ZeroBar.Control</c>
/// responda <c>get-start-anchor</c> sin pasar por el hilo de UI. El botón lo publica cuando su posición puede haber cambiado y lo
/// retira al descargarse. Una referencia inmutable: lectura y escritura atómicas, sin locks.
/// </summary>
public static class StartAnchorCache
{
    private sealed record Entry(object Owner, StartAnchorReply Anchor);

    private static Entry? _entry;

    /// <summary>El anclaje vigente, o null si la barra no tiene botón Zero (o todavía no se midió).</summary>
    public static StartAnchorReply? Current => Volatile.Read(ref _entry)?.Anchor;

    /// <summary>Publica el anclaje de <paramref name="owner"/> (la vista del botón).</summary>
    public static void Set(object owner, StartAnchorReply anchor) => Volatile.Write(ref _entry, new Entry(owner, anchor));

    /// <summary>
    /// Retira el anclaje, pero solo si lo publicó <paramref name="owner"/>: al reconstruir los widgets, la vista vieja se descarga
    /// después de que la nueva ya publicó la suya, y no debe borrarla.
    /// </summary>
    public static void Clear(object owner)
    {
        Entry? current = Volatile.Read(ref _entry);
        if (current is not null && ReferenceEquals(current.Owner, owner))
            Interlocked.CompareExchange(ref _entry, null, current);
    }
}
