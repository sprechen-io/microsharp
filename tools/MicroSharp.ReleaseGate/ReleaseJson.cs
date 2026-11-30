using System.Text.Json;
using System.Text.Json.Nodes;

namespace MicroSharp.ReleaseGate;

/// <summary>Reads the JSON values used by the release gate.</summary>
internal static class ReleaseJson
{
    public static JsonObject LoadJson(string path)
    {
        JsonNode? document;
        try
        {
            document = JsonNode.Parse(File.ReadAllText(path));
        }
        catch (JsonException exception)
        {
            throw new JsonException(exception.Message, exception);
        }

        if (document is not JsonObject obj)
        {
            throw new ReleaseGateException($"{path} is not a JSON object");
        }

        return obj;
    }

    internal static string? GetString(JsonObject obj, string name)
    {
        if (obj[name] is not JsonValue value || !value.TryGetValue<string>(out var text))
        {
            return null;
        }

        return text;
    }

    internal static bool TryLong(JsonNode? node, out long number)
    {
        number = 0;
        if (node is not JsonValue value)
        {
            return false;
        }

        if (value.TryGetValue<JsonElement>(out var element))
        {
            if (element.ValueKind != JsonValueKind.Number)
            {
                return false;
            }

            var raw = element.GetRawText();
            if (raw.Contains('.') || raw.Contains('e') || raw.Contains('E'))
            {
                return false;
            }

            return element.TryGetInt64(out number);
        }

        if (value.TryGetValue<long>(out number))
        {
            return true;
        }

        if (value.TryGetValue<int>(out var integer))
        {
            number = integer;
            return true;
        }

        return false;
    }
}
