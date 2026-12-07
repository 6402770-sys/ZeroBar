using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel chico para renombrar un escritorio virtual (T15c): título, una caja de texto con el nombre que se ve hoy (todo seleccionado, con el
/// foco al abrir) y "Guardar"/"Cancelar". Enter guarda, Esc cancela (lo cierra el marco). Vacío vuelve al nombre por defecto de Windows.
/// Quien lo abre llama a <see cref="Prepare"/> antes de <see cref="FlyoutHost.Open"/>.
/// </summary>
internal sealed class DesktopRenamePanel(Action<Guid, string> rename) : FlyoutContent
{
    private TextBox? _box;
    private Guid _id;
    private string _pendingText = "";

    /// <summary>El host que lo muestra (para cerrarlo al guardar o cancelar).</summary>
    public FlyoutHost? Host { get; set; }

    /// <param name="id">El escritorio (<see cref="Guid.Empty"/> = el actual, cuando es el único).</param>
    /// <param name="shownName">Lo que va en la caja al abrir (el nombre que se ve).</param>
    public void Prepare(Guid id, string shownName)
    {
        _id = id;
        _pendingText = shownName;
        if (_box is not null) _box.Text = shownName;
    }

    public override UIElement Build(FlyoutHost host)
    {
        var root = new StackPanel();
        TextBlock title = Cells.Label(L.T("Cambiar nombre del escritorio", "Rename desktop"), 13);
        title.FontWeight = FontWeights.SemiBold;
        root.Children.Add(new Border { Height = 32, Child = title });

        _box = FlatTextBox.Create();
        _box.Text = _pendingText;
        root.Children.Add(_box);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        Border save = FlyoutHost.CreateTextButton(L.T("Guardar", "Save"), Save, primary: true);
        Border cancel = FlyoutHost.CreateTextButton(L.T("Cancelar", "Cancel"), () => Host?.Close());
        cancel.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);
        return root;
    }

    public override void OnOpening()
    {
        if (_box is not { } box) return;
        box.Text = _pendingText;
        // El popup recién se abre después de esto: el foco va a la caja cuando ya está en pantalla.
        box.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            box.Focus();
            Keyboard.Focus(box);
            box.SelectAll();
        });
    }

    public override bool OnKeyDown(Key key)
    {
        if (key != Key.Enter) return false;
        Save();
        return true;
    }

    private void Save()
    {
        string text = _box?.Text ?? "";
        Host?.FocusFrame(); // la caja se va con el panel: el foco no puede quedar sin dueño mientras se cierra
        Host?.Close();
        if (text.Trim() == _pendingText.Trim()) return; // no se tocó: ni siquiera fija como propio el nombre por defecto
        rename(_id, text);
    }
}

