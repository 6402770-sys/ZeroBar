namespace ZeroBar.Core.Shell;

/// <summary>Mutex de instancia única. El watchdog también lo consulta para saber si ya arrancó otra ZeroBar.</summary>
public static class SingleInstance
{
    public const string MutexName = @"Local\ZeroBar.Instance";

    /// <summary>Toma el mutex. Devuelve null si ya hay otra instancia (el mutex queda sin tomar y liberado).</summary>
    public static Mutex? TryAcquire()
    {
        var mutex = new Mutex(false, MutexName);
        bool owned;
        try { owned = mutex.WaitOne(TimeSpan.Zero); }
        catch (AbandonedMutexException) { owned = true; } // el proceso anterior murió sin soltarlo: ahora es nuestro
        if (owned) return mutex;
        mutex.Dispose();
        return null;
    }

    /// <summary>True si algún proceso tiene el mutex (sin tomarlo).</summary>
    public static bool Exists()
    {
        if (!Mutex.TryOpenExisting(MutexName, out Mutex? existing)) return false;
        existing.Dispose();
        return true;
    }
}
