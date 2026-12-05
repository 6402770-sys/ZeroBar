namespace ZeroBar.Core.Shell;

public sealed record StepFailure(string Name, Exception Error);

/// <summary>
/// Corre una lista de pasos nombrados, cada uno en su try/catch: uno que falla no impide los siguientes. Es la base de las
/// salidas de ZeroBar (SPEC §Invariante de seguridad: "restaurar paso por paso en try/catch").
/// </summary>
public static class SafeSteps
{
    /// <summary>Corre todos los pasos en orden y devuelve los que fallaron (vacío si todos salieron bien).</summary>
    /// <param name="onFailure">Se llama por cada fallo (para loguearlo); si lanza, se ignora.</param>
    public static IReadOnlyList<StepFailure> Run(IEnumerable<(string Name, Action Step)> steps, Action<StepFailure>? onFailure = null)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var failed = new List<StepFailure>();
        foreach (var (name, step) in steps)
        {
            try { step(); }
            catch (Exception ex)
            {
                var failure = new StepFailure(name, ex);
                failed.Add(failure);
                try { onFailure?.Invoke(failure); } catch { /* el reporte no puede romper la salida */ }
            }
        }
        return failed;
    }
}
