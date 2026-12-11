using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Cierre de los popups propios de los widgets (desplegables de tareas y bandeja, paneles). Con <c>StaysOpen = false</c> el Popup de WPF solo se
/// cierra con clics sobre ventanas de la barra: la captura del mouse no alcanza a las otras apps, y Popup no maneja Esc (ContextMenu sí).
/// Acá el contenido toma el foco del teclado al abrir (la barra ya está en primer plano: <see cref="WidgetServices.BringBarToForeground"/>),
/// Esc lo cierra y, si el foco se va (clic en otra app o en el escritorio, Alt+Tab), también, salvo que <c>keepOnFocusLoss</c> diga que
/// por ahora no (la bandeja, mientras una app dueña de un ícono muestra su menú contextual: ese menú se lleva el primer plano).
/// </summary>
public static class PopupDismiss
{
    /// <param name="onEscape">Si se pasa, se consulta antes de cerrar con Esc: devuelve true si ya lo atendió (p. ej. cerró una caja de contraseña) y entonces el popup sigue abierto. El marco ve el Esc primero (los eventos Preview bajan de la raíz al control con foco), por eso la consulta va acá y no en el control.</param>
    /// <param name="close">Cómo cerrar (Esc o foco perdido). Sin él, <c>IsOpen = false</c> directo; los paneles pasan el cierre animado de su <c>FlyoutHost</c> (puede llamarse más de una vez mientras se cierra: debe ser idempotente).</param>
    /// <param name="keepOnFocusLoss">Si se pasa, se consulta cuando el foco sale del contenido: devuelve true para que el popup siga abierto (solo afecta a la pérdida de foco; Esc cierra igual). Quien lo usa se ocupa de cerrar o de recuperar el foco después.</param>
    public static void Attach(Popup popup, FrameworkElement content, Func<bool>? onEscape = null, Action? close = null, Func<bool>? keepOnFocusLoss = null)
    {
        Action dismiss = close ?? (() => popup.IsOpen = false);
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
            dismiss();
        };
        content.IsKeyboardFocusWithinChanged += (_, e) =>
        {
            if (e.NewValue is false && popup.IsOpen && keepOnFocusLoss?.Invoke() != true) dismiss();
        };
    }
}
