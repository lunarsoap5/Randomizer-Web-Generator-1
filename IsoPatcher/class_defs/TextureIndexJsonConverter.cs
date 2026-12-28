using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// Preserves the packed AA BB CC DD word. JSON writes a canonical eight-digit
/// hex string; legacy unsigned JSON decimal numbers remain valid on input.
/// </summary>
public sealed class TextureIndexJsonConverter : JsonConverter<uint>
{
    public override uint Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetUInt32(out uint numeric))
            return numeric;

        if (reader.TokenType == JsonTokenType.String)
        {
            string? text = reader.GetString();
            if (text != null && text.Length >= 3 && text.Length <= 10 &&
                text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                // Enforce ASCII hex explicitly, including rejection of embedded NULs.
                foreach (char c in text.AsSpan(2))
                    if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') ||
                          (c >= 'A' && c <= 'F')))
                        throw new JsonException("TextureIndex contains a non-hex character.");
                if (uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out uint packed))
                    return packed;
            }
        }

        throw new JsonException("TextureIndex must be a 0x-prefixed unsigned 32-bit hex string or a legacy unsigned integer.");
    }

    public override void Write(Utf8JsonWriter writer, uint value, JsonSerializerOptions options)
    {
        writer.WriteStringValue("0x" + value.ToString("X8", CultureInfo.InvariantCulture));
    }
}
