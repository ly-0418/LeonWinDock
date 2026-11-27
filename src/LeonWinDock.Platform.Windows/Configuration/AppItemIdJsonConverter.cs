using System.Text.Json;
using System.Text.Json.Serialization;
using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Configuration;

internal sealed class AppItemIdJsonConverter : JsonConverter<AppItemId>
{
    public override AppItemId Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("AppItemId 必须是 D 格式 GUID 字符串。");
        }

        var text = reader.GetString();
        if (text is null || !Guid.TryParseExact(text, "D", out var value))
        {
            throw new JsonException("AppItemId 必须是 D 格式 GUID 字符串。");
        }

        return new AppItemId(value);
    }

    public override void Write(
        Utf8JsonWriter writer,
        AppItemId value,
        JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value.ToString("D"));
    }
}
