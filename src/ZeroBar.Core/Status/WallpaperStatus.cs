using System.Globalization;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Orden en que el widget "Fondos de pantalla" elige el siguiente fondo.</summary>
public enum WallpaperOrder { Random, Sequential }

/// <summary>Estado de la carpeta de fondos, para el tooltip y el panel.</summary>
public enum WallpaperFolderState { Ok, Missing, Empty }

/// <summary>Lógica pura del widget "Fondos de pantalla" (T17g): ajustes, filtro de imágenes, elección del siguiente fondo y textos.</summary>
public static class WallpaperText
{
    /// <summary>Segoe Fluent Icons: E91B Picture (catálogo y celda).</summary>
    public const string CatalogGlyph = "\uE91B";

    public const string FolderKey = "folder", IntervalKey = "interval", OrderKey = "order";

    /// <summary>Tope de imágenes que se listan de la carpeta.</summary>
    public const int MaxImages = 500;

    /// <summary>Extensiones que se aceptan (sin distinguir mayúsculas).</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".jpg", ".jpeg", ".png", ".bmp", ".jfif"];

    /// <summary>Cambiar solo: minutos entre cambios (0 = nunca): nunca, 15 min, 30 min, 1 h, 3 h, 24 h.</summary>
    public static IReadOnlyList<int> IntervalChoices { get; } = [0, 15, 30, 60, 180, 1440];

    public const int DefaultIntervalMinutes = 0;

    /// <summary>Carpeta por defecto: Imágenes del usuario.</summary>
    public static string DefaultFolder() => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);

    public static int ParseInterval(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int m) && IntervalChoices.Contains(m) ? m : DefaultIntervalMinutes;

    public static string IntervalLabel(int minutes, Lang lang) => minutes switch
    {
        0 => lang == Lang.En ? "Never" : "Nunca",
        < 60 => $"{minutes} min",
        _ => $"{minutes / 60} h",
    };

    public static WallpaperOrder ParseOrder(string? value) =>
        string.Equals(value?.Trim(), "sequential", StringComparison.OrdinalIgnoreCase) ? WallpaperOrder.Sequential : WallpaperOrder.Random;

    public static string OrderValue(WallpaperOrder order) => order == WallpaperOrder.Sequential ? "sequential" : "random";

    public static string OrderLabel(WallpaperOrder order, Lang lang) => order == WallpaperOrder.Sequential
        ? (lang == Lang.En ? "In order" : "En orden")
        : (lang == Lang.En ? "Random" : "Aleatorio");

    public static bool IsImage(string? path) =>
        !string.IsNullOrEmpty(path) && Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>De los archivos de primer nivel, los que son imagen, ordenados por nombre (sin distinguir mayúsculas) y hasta <see cref="MaxImages"/>.</summary>
    public static IReadOnlyList<string> FilterImages(IEnumerable<string> files) =>
        [.. files.Where(IsImage).OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).Take(MaxImages)];

    /// <summary>Posición de <paramref name="current"/> en la lista (sin distinguir mayúsculas), -1 si es desconocido o no está.</summary>
    public static int IndexOf(IReadOnlyList<string> images, string? current)
    {
        if (string.IsNullOrWhiteSpace(current)) return -1;
        for (int i = 0; i < images.Count; i++)
            if (string.Equals(images[i], current, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>
    /// El siguiente fondo. Aleatorio nunca repite el actual si hay 2 o más; en orden es el siguiente por nombre con vuelta. Con el actual
    /// desconocido: el primero en orden, uno cualquiera al azar. null si no hay imágenes. <paramref name="random"/> devuelve un entero en [0, max).
    /// </summary>
    public static string? NextPick(IReadOnlyList<string> images, string? current, WallpaperOrder order, Func<int, int> random)
    {
        if (images.Count == 0) return null;
        int at = IndexOf(images, current);
        if (order == WallpaperOrder.Sequential) return images[at < 0 ? 0 : (at + 1) % images.Count];
        if (at < 0 || images.Count == 1) return images[random(images.Count)];
        int pick = random(images.Count - 1);
        return images[pick >= at ? pick + 1 : pick];
    }

    public static string Tooltip(WallpaperFolderState state, string? currentFile, Lang lang)
    {
        bool en = lang == Lang.En;
        switch (state)
        {
            case WallpaperFolderState.Missing:
                return en ? "The wallpaper folder doesn't exist\nClick: choose a folder" : "La carpeta de fondos no existe\nClic: elegir carpeta";
            case WallpaperFolderState.Empty:
                return en ? "No images in the wallpaper folder\nClick: choose a folder" : "No hay imágenes en la carpeta de fondos\nClic: elegir carpeta";
        }
        string name = string.IsNullOrWhiteSpace(currentFile) ? (en ? "unknown" : "desconocido") : Path.GetFileName(currentFile);
        return en ? $"Wallpaper: {name}\nClick: choose · Wheel: next" : $"Fondo: {name}\nClic: elegir · Rueda: siguiente";
    }

    /// <summary>Mensaje del panel cuando no hay nada que mostrar.</summary>
    public static string PanelMessage(WallpaperFolderState state, Lang lang) => state switch
    {
        WallpaperFolderState.Missing => lang == Lang.En ? "The folder doesn't exist." : "La carpeta no existe.",
        WallpaperFolderState.Empty => lang == Lang.En ? "No images in this folder." : "No hay imágenes en esta carpeta.",
        _ => "",
    };
}
