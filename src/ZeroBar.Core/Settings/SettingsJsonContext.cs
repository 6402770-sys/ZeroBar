// Origen: ZeroStart/src/ZeroStart.Core/Settings/SettingsJsonContext.cs
using System.Text.Json.Serialization;
using ZeroBar.Core.Presets;

namespace ZeroBar.Core.Settings;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(BarSettings))]
[JsonSerializable(typeof(UserPreset))]
[JsonSerializable(typeof(PresetSnapshot))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
