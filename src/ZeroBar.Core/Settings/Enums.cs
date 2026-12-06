using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZeroBar.Core.Settings;

/// <summary>Modo de bordes (SPEC §Bordes dinámicos).</summary>
[JsonConverter(typeof(BarModeJsonConverter))]
public enum BarMode { Docked, Floating, Islands, Dynamic }

/// <summary>Borde de la pantalla donde va la barra.</summary>
[JsonConverter(typeof(BarEdgeJsonConverter))]
public enum BarEdge { Bottom, Top }

[JsonConverter(typeof(AutoHideModeJsonConverter))]
public enum AutoHideMode { Never, Always, WhenTouched }

/// <summary>Las tres zonas de la barra, en orden de izquierda a derecha.</summary>
[JsonConverter(typeof(BarZoneJsonConverter))]
public enum BarZone { Left, Center, Right }

/// <summary>Qué hace el botón Zero cuando ZeroStart está instalado pero no está abierto.</summary>
[JsonConverter(typeof(ZeroStartClosedActionJsonConverter))]
public enum ZeroStartClosedAction { LaunchZeroStart, WindowsStart }

/// <summary>Lectura tolerante de enums por nombre: un valor desconocido (o numérico) da el fallback en vez de invalidar el archivo.</summary>
public static class EnumText
{
    public static T Parse<T>(string? text, T fallback) where T : struct, Enum
    {
        // Solo nombres: Enum.TryParse también acepta "3", "-1" o "A, B" (flags), que acá no son válidos.
        string name = text?.Trim() ?? "";
        if (name.Length == 0 || !name.All(char.IsAsciiLetter)) return fallback;
        return Enum.TryParse(name, ignoreCase: true, out T value) && Enum.IsDefined(value) ? value : fallback;
    }
}

/// <summary>Convierte un enum a/desde su nombre; valor desconocido → <see cref="Fallback"/>.</summary>
public abstract class TolerantEnumJsonConverter<T> : JsonConverter<T> where T : struct, Enum
{
    protected abstract T Fallback { get; }

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String) return EnumText.Parse(reader.GetString(), Fallback);
        reader.Skip();
        return Fallback;
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

public sealed class BarModeJsonConverter : TolerantEnumJsonConverter<BarMode>
{
    protected override BarMode Fallback => BarMode.Floating;
}

public sealed class BarEdgeJsonConverter : TolerantEnumJsonConverter<BarEdge>
{
    protected override BarEdge Fallback => BarEdge.Bottom;
}

public sealed class AutoHideModeJsonConverter : TolerantEnumJsonConverter<AutoHideMode>
{
    protected override AutoHideMode Fallback => AutoHideMode.Never;
}

public sealed class ZeroStartClosedActionJsonConverter : TolerantEnumJsonConverter<ZeroStartClosedAction>
{
    protected override ZeroStartClosedAction Fallback => ZeroStartClosedAction.LaunchZeroStart;
}

public sealed class BarZoneJsonConverter : TolerantEnumJsonConverter<BarZone>
{
    protected override BarZone Fallback => BarZone.Center;
}
