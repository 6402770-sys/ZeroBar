using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de Notas y pendientes (T15d2b). Arriba dos pestañas de texto ("Pendientes (3)" / "Notas"; la elegida en SemiBold con una barra de 2 px
/// de acento debajo, la otra gris; la última elegida se recuerda durante la sesión).
/// <para>
/// Pendientes: caja de una línea (Enter agrega y vacía la caja) y la lista (pendientes primero, hechos después en gris y tachados): casilla,
/// texto con ajuste de línea y, al pasar el mouse por la fila, el botón de borrar (su lugar queda reservado). Con algún hecho, "Borrar completados".
/// </para>
/// <para>
/// Notas: caja de varias líneas (Enter = salto de línea; Ctrl+Enter o "Guardar" agrega) y la lista, las nuevas primero: texto (con sus saltos),
/// fecha en gris y, al pasar el mouse, los botones copiar (queda "Copiado" hasta que el mouse sale de la nota) y borrar.
/// </para>
/// Las dos páginas se arman una vez; el borrador de cada caja sobrevive a cerrar el panel. Solo escucha al almacén mientras está abierto y
/// repinta las listas con cada cambio.
/// </summary>
internal sealed class NotesPanel : FlyoutContent
{
    private enum Tab { Todos, Notes }

    private const double ListMaxHeight = 280;

    private static Tab s_lastTab = Tab.Todos; // se recuerda mientras el proceso viva

    private readonly NotesStore _store;
    private readonly StackPanel _todoPage = new(), _notePage = new(), _todoList = new(), _noteList = new();
    private readonly Dictionary<Tab, (Border Button, TextBlock Label, Border Bar)> _tabs = [];
    private FlyoutHost? _host;
    private TextBox? _todoBox, _noteBox;
    private Tab _tab = s_lastTab;
    private bool _subscribed, _open;

    public NotesPanel(NotesStore store) => _store = store;

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();

        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Height = 32, Margin = new Thickness(-4, 0, 0, 8) };
        tabs.Children.Add(CreateTab(Tab.Todos));
        Border notesTab = CreateTab(Tab.Notes);
        notesTab.Margin = new Thickness(8, 0, 0, 0); // 4 de relleno de cada pestaña + 8 = 16 entre los textos
        tabs.Children.Add(notesTab);
        root.Children.Add(tabs);

        // Pendientes
        TextBox todoBox = _todoBox = FlatTextBox.Create();
        todoBox.MaxLength = NotesDocument.MaxTodoText;
        todoBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
            e.Handled = true;
            if (todoBox.Text.Trim().Length == 0) return;
            string text = todoBox.Text;
            todoBox.Clear();
            _store.AddTodo(text);
        };
        _todoPage.Children.Add(FlatTextBox.WithHint(todoBox, L.T("Agregar pendiente…", "Add a to-do…")));
        _todoPage.Children.Add(_todoList);
        _todoList.Margin = new Thickness(0, 8, 0, 0);

        // Notas
        TextBox noteBox = _noteBox = FlatTextBox.CreateMultiline();
        noteBox.MaxLength = NotesDocument.MaxNoteText;
        noteBox.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control) return;
            e.Handled = true;
            SaveNote();
        };
        _notePage.Children.Add(FlatTextBox.WithHint(noteBox, L.T("Escribí una nota…", "Write a note…"), top: true));
        Border save = FlyoutHost.CreateTextButton(L.T("Guardar", "Save"), SaveNote, primary: true);
        save.HorizontalAlignment = HorizontalAlignment.Right;
        save.Margin = new Thickness(0, 8, 0, 0);
        _notePage.Children.Add(save);
        _notePage.Children.Add(_noteList);
        _noteList.Margin = new Thickness(0, 8, 0, 0);

        root.Children.Add(_todoPage);
        root.Children.Add(_notePage);
        ApplyTab();
        Repaint(_store.Document);
        return root;
    }

    public override void OnOpening()
    {
        _open = true;
        if (!_subscribed)
        {
            _subscribed = true;
            _store.Changed += Repaint;
        }
        Repaint(_store.Document);
        FocusInput();
    }

    public override void OnClosed()
    {
        _open = false;
        if (!_subscribed) return;
        _subscribed = false;
        _store.Changed -= Repaint;
    }

    // ---- Pestañas ----

    private Border CreateTab(Tab tab)
    {
        TextBlock label = Cells.Label("", 13);
        var bar = new Border { Height = 2, CornerRadius = new CornerRadius(1), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) };
        bar.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);
        var inner = new Grid();
        inner.Children.Add(label);
        inner.Children.Add(bar);
        var button = new Border
        {
            Height = 32,
            Padding = new Thickness(4, 0, 4, 0),
            CornerRadius = new CornerRadius(4),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = inner,
            UseLayoutRounding = true,
        };
        Motion.AttachPress(button, PressStyle.Row);
        Cells.OnClick(button, () => SetTab(tab));
        _tabs[tab] = (button, label, bar);
        return button;
    }

    private void SetTab(Tab tab)
    {
        if (tab == _tab) return;
        _host?.FocusFrame(); // lo enfocado se oculta: el foco no puede quedar sin dueño o el panel se cierra
        _tab = s_lastTab = tab;
        ApplyTab();
        FocusInput();
    }

    private void ApplyTab()
    {
        _todoPage.Visibility = _tab == Tab.Todos ? Visibility.Visible : Visibility.Collapsed;
        _notePage.Visibility = _tab == Tab.Notes ? Visibility.Visible : Visibility.Collapsed;
        foreach ((Tab tab, (Border _, TextBlock label, Border bar)) in _tabs)
        {
            bool selected = tab == _tab;
            label.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            label.SetResourceReference(TextBlock.ForegroundProperty, selected ? BarResources.Text : BarResources.Gray);
            bar.Visibility = selected ? Visibility.Visible : Visibility.Hidden;
        }
    }

    // El popup recién se abre después de OnOpening: el foco va a la caja cuando ya está en pantalla.
    private void FocusInput()
    {
        TextBox? box = _tab == Tab.Todos ? _todoBox : _noteBox;
        box?.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!_open || box is null || !box.IsVisible) return;
            box.Focus();
            Keyboard.Focus(box);
        });
    }

    private void SaveNote()
    {
        if (_noteBox is not { } box || box.Text.Trim().Length == 0) return;
        string text = box.Text;
        box.Clear();
        _store.AddNote(text);
        if (!box.IsKeyboardFocused) FocusInput(); // el botón Guardar se llevó el foco
    }

    // ---- Listas ----

    private void Repaint(NotesDocument doc)
    {
        // Las filas se reemplazan: si una tenía el foco (la casilla clicada), el foco vuelve al marco antes o el panel se cierra.
        if (Keyboard.FocusedElement is not TextBox) _host?.FocusFrame();
        Lang lang = L.Current;
        _tabs[Tab.Todos].Label.Text = NotesText.TodosTab(doc.PendingCount, lang);
        _tabs[Tab.Notes].Label.Text = NotesText.NotesTab(lang);
        RenderTodos(doc);
        RenderNotes(doc);
    }

    private static TextBlock Gray(string text, double size)
    {
        TextBlock t = Cells.Label(text, size);
        t.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        return t;
    }

    private void RenderTodos(NotesDocument doc)
    {
        _todoList.Children.Clear();
        if (doc.Todos.Count == 0)
        {
            TextBlock empty = Gray(L.T("Sin pendientes", "No to-dos"), 13);
            empty.Margin = new Thickness(0, 8, 0, 8);
            _todoList.Children.Add(empty);
            return;
        }
        var rows = new StackPanel();
        foreach (TodoItem todo in doc.OrderedTodos()) rows.Children.Add(TodoRow(todo));
        _todoList.Children.Add(new ThinScrollViewer(32, ListMaxHeight) { Content = rows });
        if (doc.Todos.Any(t => t.Done))
        {
            Border clear = FlyoutHost.CreateTextButton(L.T("Borrar completados", "Clear completed"), _store.ClearDone);
            clear.HorizontalAlignment = HorizontalAlignment.Left;
            clear.Margin = new Thickness(0, 8, 0, 0);
            _todoList.Children.Add(clear);
        }
    }

    private UIElement TodoRow(TodoItem todo)
    {
        var grid = new Grid { MinHeight = 32, Background = Brushes.Transparent }; // fondo no nulo: el mouse vale también en los huecos
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var check = new FlatCheckBox("") { IsChecked = todo.Done, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0) };
        check.Toggled += _ => _store.ToggleTodo(todo.Id);
        grid.Children.Add(check);

        TextBlock text = Cells.Label(todo.Text, 13);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new Thickness(0, 7, 4, 7);
        text.Cursor = Cursors.Hand;
        if (todo.Done)
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            text.TextDecorations = TextDecorations.Strikethrough;
        }
        Cells.OnClick(text, () => _store.ToggleTodo(todo.Id));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        Border delete = FlyoutHost.CreateGlyphButton("", L.T("Borrar", "Delete"), () => _store.RemoveTodo(todo.Id));
        delete.VerticalAlignment = VerticalAlignment.Top;
        delete.Margin = new Thickness(0, 2, 0, 0);
        delete.Visibility = Visibility.Hidden; // Hidden y no Collapsed: el lugar queda reservado
        Grid.SetColumn(delete, 2);
        grid.Children.Add(delete);
        grid.MouseEnter += (_, _) => delete.Visibility = Visibility.Visible;
        grid.MouseLeave += (_, _) => delete.Visibility = Visibility.Hidden;
        return grid;
    }

    private void RenderNotes(NotesDocument doc)
    {
        _noteList.Children.Clear();
        if (doc.Notes.Count == 0)
        {
            TextBlock empty = Gray(L.T("Sin notas", "No notes"), 13);
            empty.Margin = new Thickness(0, 8, 0, 8);
            _noteList.Children.Add(empty);
            return;
        }
        var rows = new StackPanel();
        DateTimeOffset now = DateTimeOffset.Now;
        bool first = true;
        foreach (NoteItem note in doc.OrderedNotes())
        {
            if (!first)
            {
                var line = new Border { Height = 1, SnapsToDevicePixels = true };
                line.SetResourceReference(Border.BackgroundProperty, BarResources.FlyoutBorder);
                rows.Children.Add(line);
            }
            first = false;
            rows.Children.Add(NoteRow(note, now));
        }
        _noteList.Children.Add(new ThinScrollViewer(32, ListMaxHeight) { Content = rows });
    }

    private UIElement NoteRow(NoteItem note, DateTimeOffset now)
    {
        var grid = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 8, 0, 8) };
        var stack = new StackPanel();
        TextBlock text = Cells.Label(note.Text, 13);
        text.TextWrapping = TextWrapping.Wrap; // los saltos de línea de la nota se conservan
        stack.Children.Add(text);
        TextBlock date = Gray(NotesText.NoteDate(note.Created, L.Current, now), 11);
        date.Margin = new Thickness(0, 2, 0, 0);
        stack.Children.Add(date);
        grid.Children.Add(stack);

        string copyTip = L.T("Copiar", "Copy");
        Border? copy = null;
        copy = FlyoutHost.CreateGlyphButton("", copyTip, () =>
        {
            try
            {
                Clipboard.SetText(note.Text);
                if (copy is not null) copy.ToolTip = L.T("Copiado", "Copied");
            }
            catch (Exception ex) { Log.Warn("notas: no se pudo copiar al portapapeles", ex); } // el portapapeles puede estar tomado por otro proceso
        });
        Border delete = FlyoutHost.CreateGlyphButton("", L.T("Borrar", "Delete"), () => _store.RemoveNote(note.Id));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden };
        buttons.Children.Add(copy);
        buttons.Children.Add(delete);
        var backing = new Border { CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden, Child = buttons };
        backing.SetResourceReference(Border.BackgroundProperty, BarResources.FlyoutOpaque); // tapa el texto que quede debajo
        buttons.Visibility = Visibility.Visible;
        grid.Children.Add(backing);
        grid.MouseEnter += (_, _) => backing.Visibility = Visibility.Visible;
        grid.MouseLeave += (_, _) =>
        {
            backing.Visibility = Visibility.Hidden;
            copy.ToolTip = copyTip;
        };
        return grid;
    }
}
