using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>
/// La última ventana "de verdad" que estuvo en primer plano (T15c): <paramref name="Hwnd"/> 0 = ninguna (escritorio o shell). Igualdad por valor:
/// el vigilante solo avisa cuando cambia el título, el estado de maximizada o lo que permite el estilo. El ícono no va acá (no es de Core):
/// la vista lo pide por <paramref name="Hwnd"/>.
/// </summary>
public sealed record ForegroundWindowSnapshot(long Hwnd, string Title, bool CanMinimize, bool CanMaximize, bool IsMaximized)
{
    public static ForegroundWindowSnapshot None { get; } = new(0, "", false, false, false);

    public bool HasWindow => Hwnd != 0;
}

/// <summary>Lo que se sabe de una ventana para decidir si cuenta como "la ventana activa" (se arma en Platform; la decisión es pura).</summary>
/// <param name="ClassName">Clase de la ventana (<c>GetClassName</c>).</param>
/// <param name="Style">Estilo (<c>GWL_STYLE</c>).</param>
/// <param name="ExStyle">Estilo extendido (<c>GWL_EXSTYLE</c>).</param>
/// <param name="Cloaked">DWMWA_CLOAKED distinto de 0 (escritorio virtual ajeno, UWP suspendida).</param>
/// <param name="OwnProcess">La ventana es de este proceso.</param>
/// <param name="OwnedByOwnProcess">Su ventana propietaria (<c>GW_OWNER</c>) es de este proceso.</param>
public readonly record struct ForegroundWindowFacts(string ClassName, long Style, long ExStyle, bool Cloaked, bool OwnProcess, bool OwnedByOwnProcess);

/// <summary>Qué hacer con una ventana que pasó al primer plano.</summary>
public enum ForegroundDecision
{
    /// <summary>Es una ventana de aplicación: pasa a ser la objetivo.</summary>
    Track,

    /// <summary>No cuenta (propia, herramienta, invisible, oculta): se conserva la objetivo anterior.</summary>
    Keep,

    /// <summary>Es el escritorio o la barra de Windows: no hay ventana activa.</summary>
    Clear,
}

/// <summary>Decisiones puras sobre ventanas en primer plano y estilos Win32 (T15c).</summary>
public static class ForegroundRules
{
    public const long WsVisible = 0x10000000, WsMinimizeBox = 0x00020000, WsMaximizeBox = 0x00010000;
    public const long WsExToolWindow = 0x00000080, WsExAppWindow = 0x00040000;

    private static readonly string[] ShellClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    /// <summary>El escritorio y las barras de tareas: con una de ellas en primer plano no hay ventana activa.</summary>
    public static bool IsShellClass(string? className) =>
        className is not null && ShellClasses.Any(c => string.Equals(c, className, StringComparison.OrdinalIgnoreCase));

    /// <summary>Ventana de herramienta (<c>WS_EX_TOOLWINDOW</c>) que no pidió estar en la barra de tareas (<c>WS_EX_APPWINDOW</c>).</summary>
    public static bool IsToolWindow(long exStyle) => (exStyle & WsExToolWindow) != 0 && (exStyle & WsExAppWindow) == 0;

    public static bool IsVisible(long style) => (style & WsVisible) != 0;

    public static bool HasMinimizeBox(long style) => (style & WsMinimizeBox) != 0;

    public static bool HasMaximizeBox(long style) => (style & WsMaximizeBox) != 0;

    public static ForegroundDecision Decide(ForegroundWindowFacts window)
    {
        if (IsShellClass(window.ClassName)) return ForegroundDecision.Clear;
        if (window.OwnProcess || window.OwnedByOwnProcess) return ForegroundDecision.Keep;
        if (!IsVisible(window.Style) || window.Cloaked || IsToolWindow(window.ExStyle)) return ForegroundDecision.Keep;
        return ForegroundDecision.Track;
    }
}

/// <summary>Textos del widget de Título de ventana (puros).</summary>
public static class WindowTitleText
{
    /// <summary>Anchos de la celda que ofrece la página Widgets (px) y el de fábrica.</summary>
    public static IReadOnlyList<int> Widths { get; } = [160, 240, 320];

    public const int DefaultWidth = 240;

    /// <summary>El título en una sola línea: los saltos y los espacios repetidos se vuelven un espacio y se recorta. Vacío si no hay título.</summary>
    public static string Clean(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "";
        var chars = new char[title.Length];
        int n = 0;
        bool space = false;
        foreach (char c in title.Trim())
        {
            if (char.IsControl(c) || char.IsWhiteSpace(c))
            {
                space = true;
                continue;
            }
            if (space && n > 0) chars[n++] = ' ';
            space = false;
            chars[n++] = c;
        }
        return new string(chars, 0, n);
    }

    public static string NoWindow(Lang lang) => lang == Lang.En ? "Desktop" : "Escritorio";

    /// <summary>La celda muestra el texto gris del escritorio (sin ventana).</summary>
    public static bool IsPlaceholder(ForegroundWindowSnapshot snapshot) => !snapshot.HasWindow;

    /// <summary>Texto de la celda: el título; "—" si la ventana no tiene; "Escritorio"/"Desktop" si no hay ventana.</summary>
    public static string CellText(ForegroundWindowSnapshot snapshot, Lang lang)
    {
        if (!snapshot.HasWindow) return NoWindow(lang);
        string title = Clean(snapshot.Title);
        return title.Length > 0 ? title : "—";
    }

    /// <summary>Tooltip: el título completo (sin recortar), o lo mismo que la celda sin ventana.</summary>
    public static string Tooltip(ForegroundWindowSnapshot snapshot, Lang lang) => CellText(snapshot, lang);
}

/// <summary>Los tres botones del widget de Controles de ventana.</summary>
public enum WindowControl { Minimize, Maximize, Close }

/// <summary>Glifos, tooltips y comandos del widget de Controles de ventana (puros).</summary>
public static class WindowControlsText
{
    /// <summary>Segoe Fluent Icons: E921 ChromeMinimize, E922 ChromeMaximize, E923 ChromeRestore, E8BB ChromeClose.</summary>
    public const string MinimizeGlyph = "", MaximizeGlyph = "", RestoreGlyph = "", CloseGlyph = "";

    /// <summary>Comandos de <c>WM_SYSCOMMAND</c>.</summary>
    public const int ScMinimize = 0xF020, ScMaximize = 0xF030, ScRestore = 0xF120, ScClose = 0xF060;

    public static string Glyph(WindowControl control, bool isMaximized) => control switch
    {
        WindowControl.Minimize => MinimizeGlyph,
        WindowControl.Maximize => isMaximized ? RestoreGlyph : MaximizeGlyph,
        _ => CloseGlyph,
    };

    public static string Tooltip(WindowControl control, bool isMaximized, Lang lang) => (control, lang) switch
    {
        (WindowControl.Minimize, Lang.En) => "Minimize",
        (WindowControl.Minimize, _) => "Minimizar",
        (WindowControl.Maximize, Lang.En) => isMaximized ? "Restore" : "Maximize",
        (WindowControl.Maximize, _) => isMaximized ? "Restaurar" : "Maximizar",
        (_, Lang.En) => "Close",
        _ => "Cerrar",
    };

    /// <summary>Sin ventana todo está apagado; minimizar y maximizar dependen de <c>WS_MINIMIZEBOX</c>/<c>WS_MAXIMIZEBOX</c>; cerrar siempre.</summary>
    public static bool IsEnabled(WindowControl control, ForegroundWindowSnapshot snapshot) =>
        snapshot.HasWindow && control switch
        {
            WindowControl.Minimize => snapshot.CanMinimize,
            WindowControl.Maximize => snapshot.CanMaximize,
            _ => true,
        };

    /// <summary>El <c>SC_*</c> que se manda a la ventana: maximizar sobre una maximizada la restaura.</summary>
    public static int Command(WindowControl control, bool isMaximized) => control switch
    {
        WindowControl.Minimize => ScMinimize,
        WindowControl.Maximize => isMaximized ? ScRestore : ScMaximize,
        _ => ScClose,
    };
}
