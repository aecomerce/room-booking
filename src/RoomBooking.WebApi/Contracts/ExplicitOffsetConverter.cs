using System.Text.Json;
using System.Text.Json.Serialization;

namespace RoomBooking.WebApi.Contracts;

internal sealed class ExplicitOffsetConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var value = reader.GetString()!;
            var hasOffset = value.EndsWith('Z')
                || (value.Length >= 6 && value[^6] is '+' or '-' && value[^3] == ':');
            if (hasOffset && reader.TryGetDateTimeOffset(out var instant))
                return instant;
        }

        throw new JsonException("Expected ISO 8601 time with an explicit offset or Z");
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.UtcDateTime);
}
