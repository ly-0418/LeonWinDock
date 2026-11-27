using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Configuration;

internal static class DockConfigurationJson
{
    public const int EnvelopeVersion = 1;

    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false,
        };

        options.Converters.Add(new AppItemIdJsonConverter());
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        return options;
    }
}

internal sealed record StorageEnvelope(
    int EnvelopeVersion,
    long Revision,
    DockConfiguration Configuration);

internal sealed class StorageEnvelopeDto
{
    public int? EnvelopeVersion { get; init; }

    public long? Revision { get; init; }

    public DockConfigurationDto? Configuration { get; init; }
}

internal sealed class DockConfigurationDto
{
    public int? SchemaVersion { get; init; }

    public List<AppItem>? Apps { get; init; }

    public List<DockEntry>? Entries { get; init; }
}
