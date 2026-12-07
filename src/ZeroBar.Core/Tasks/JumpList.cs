namespace ZeroBar.Core.Tasks;

/// <summary>
/// Una entrada de la jump list ya interpretada (Platform carga el ShellLink): título, ícono y los bytes del link para lanzarla.
/// Un separador no tiene título ni se lanza.
/// </summary>
public sealed record JumpListItem(string Title, bool IsSeparator, JumpListFileEntry Link)
{
    /// <summary>Ícono de 16 px (escalado al DPI) del link; null si no hay.</summary>
    public IconPixels? Icon { get; init; }

    /// <summary>
    /// Imagen propia de la entrada (PNG/JPG de una app empaquetada: foto de un chat, ícono de un perfil), ya resuelta a un archivo; la
    /// decodifica la vista. Vacío si no tiene. Sin <see cref="Icon"/> ni imagen, el menú usa el ícono de la app.
    /// </summary>
    public string IconPath { get; init; } = "";
}

/// <summary>Una categoría para mostrar: las tareas de la app o una categoría personalizada con su nombre.</summary>
public sealed record JumpListCategory(JumpListFileCategoryKind Kind, string Name, IReadOnlyList<JumpListItem> Items);

/// <summary>Las listas personalizadas de una app (sin recientes/frecuentes, que viven en <c>AutomaticDestinations</c>).</summary>
public sealed record JumpList(IReadOnlyList<JumpListCategory> Categories)
{
    public static readonly JumpList Empty = new([]);
}

/// <summary>Lee y lanza jump lists (Platform). Nunca lanza excepciones: un error = sin jump list y una advertencia en el log.</summary>
public interface IJumpLists
{
    /// <summary>
    /// La jump list de la app del botón, con íconos de <paramref name="iconPx"/> de lado; <paramref name="darkTheme"/> elige las
    /// variantes de tema de las imágenes de apps empaquetadas. Usa una caché por archivo y fecha de modificación: si nada cambió, la
    /// tarea ya viene completada.
    /// </summary>
    Task<JumpList> ReadAsync(TaskButton button, int iconPx, bool darkTheme);

    /// <summary>Ejecuta la entrada como lo hace Windows (sin esperar). Los errores se loguean.</summary>
    void Launch(JumpListItem item);
}

public enum JumpListRowKind { Header, Item, Separator }

/// <summary>Una fila del menú armado desde la jump list. <see cref="Item"/> solo en las filas <see cref="JumpListRowKind.Item"/>.</summary>
public readonly record struct JumpListRow(JumpListRowKind Kind, JumpListCategory Category, JumpListItem? Item = null);

/// <summary>Cómo va la jump list arriba del menú del botón, como Windows 11. Puro.</summary>
public static class JumpListMenu
{
    /// <summary>
    /// Filas en orden: por cada categoría con alguna entrada, su encabezado y sus entradas, con los separadores de la app (sin
    /// separadores al principio, al final ni dos seguidos). Las categorías personalizadas van en el orden del archivo y las tareas al
    /// final, como en la barra de Windows. Vacío si no hay nada que mostrar.
    /// </summary>
    public static IReadOnlyList<JumpListRow> Rows(JumpList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        var rows = new List<JumpListRow>();
        IEnumerable<JumpListCategory> ordered = list.Categories.Where(c => c.Kind == JumpListFileCategoryKind.Custom)
            .Concat(list.Categories.Where(c => c.Kind == JumpListFileCategoryKind.Tasks));
        foreach (JumpListCategory category in ordered)
        {
            var items = new List<JumpListRow>();
            bool pendingSeparator = false;
            foreach (JumpListItem item in category.Items)
            {
                if (item.IsSeparator) { pendingSeparator = items.Count > 0; continue; }
                if (item.Title.Length == 0) continue;
                if (pendingSeparator) items.Add(new JumpListRow(JumpListRowKind.Separator, category));
                pendingSeparator = false;
                items.Add(new JumpListRow(JumpListRowKind.Item, category, item));
            }
            if (items.Count == 0) continue;
            rows.Add(new JumpListRow(JumpListRowKind.Header, category));
            rows.AddRange(items);
        }
        return rows;
    }
}
