using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Cierre de los popups propios de los widgets (desplegables de tareas y bandeja). Con <c>StaysOpen = false</c> el Popup de WPF solo se
/// cierra con clics sobre ventanas de la barra: la captura del mouse no alcanza a las otras apps, y Popup no maneja Esc (ContextMenu sí).
/// Acá el contenido toma el foco del teclado al abrir (la barra ya está en primer plano: <see cref="WidgetServices.BringBarToForeground"/>),
/// Esc lo cierra y, si el foco se va (clic en otra app o en el escritorio, Alt+Tab), también.
/// </summary>
public static class PopupDismiss
{
    /// <param name="onEscape">Si se pasa, se consulta antes de cerrar con Esc: devuelve true si ya lo atendió (p. ej. cerró una caja de contraseña) y entonces el popup sigue abierto. El marco ve el Esc primero (los eventos Preview bajan de la raíz al control con foco), por eso la consulta va acá y no en el control.</param>
    public static void Attach(Popup popup, FrameworkElement content, Func<bool>? onEscape = null)
    {
        content.Focusable = true;
        content.FocusVisualStyle = null;
        popup.Opened += (_, _) =>
            // Después del layout: el HWND del popup recién existe y el foco puede entrar.
            content.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { if (popup.IsOpen) Keyboard.Focus(content); });
        content.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (onEscape?.Invoke() == true) return;
            popup.IsOpen = false;
        };
        content.IsKeyboardFocusWithinChanged += (_, e) =>
        {
            if (e.NewValue is false && popup.IsOpen) popup.IsOpen = false;
        };
    }
}
