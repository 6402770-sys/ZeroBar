// Origen: ZeroStart/src/ZeroStart.Core/Settings/SettingsStore.cs (WriteAtomic, extraído para usarlo también en ZeroTheme)
namespace ZeroBar.Core.IO;

/// <summary>Escritura atómica: archivo temporal en la misma carpeta, flush a disco y <c>File.Move</c> con overwrite.</summary>
public static class AtomicFile
{
    public static void Write(string path, Action<Stream> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        string dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        Directory.CreateDirectory(dir);
        string tmp = Path.Combine(dir, $"{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                write(fs);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* best effort */ }
            throw;
        }
    }

    /// <summary>Lee el archivo sin el BOM UTF-8 (lo agregan PowerShell 5.1 y algunos editores; System.Text.Json no lo acepta en bytes).</summary>
    public static byte[] ReadAllBytesWithoutBom(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        return bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? bytes[3..] : bytes;
    }
}
