using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>Unidades fijas con <see cref="DriveInfo"/> (sin P/Invoke). Las extraíbles y de red se excluyen, así que no deberían bloquear; igual conviene llamarlo fuera del hilo de UI.</summary>
public static class DiskReader
{
    /// <summary>"C:" de <c>%SystemDrive%</c>.</summary>
    public static string SystemDrive => DiskText.SystemDrive(Environment.GetEnvironmentVariable("SystemDrive"));

    /// <summary>Las unidades fijas listas, con tamaño y espacio libre. Una que falle se omite.</summary>
    public static IReadOnlyList<DiskInfo> ReadFixed()
    {
        var result = new List<DiskInfo>();
        try
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                    string? letter = DiskText.NormalizeDrive(drive.Name);
                    if (letter is null) continue;
                    string? label = null;
                    try { label = drive.VolumeLabel; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                    result.Add(new DiskInfo(letter, label, (ulong)Math.Max(0, drive.TotalSize), (ulong)Math.Max(0, drive.AvailableFreeSpace)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.Warn($"disco: no se pudo leer la unidad {drive.Name}", ex);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("disco: no se pudieron listar las unidades", ex);
        }
        return result;
    }
}
