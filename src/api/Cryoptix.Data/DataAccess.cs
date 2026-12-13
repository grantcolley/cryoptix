using Cryoptix.Strategy.Data;
using Cryoptix.Strategy.Indicators;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cryoptix.Data
{
    public class DataAccess : IData
    {
        public async Task<List<Strategy.Strategies.Strategy>> GetStrategiesAsync()
        {
            await using var stream = typeof(DataAccess).Assembly.GetManifestResourceStream("Cryoptix.Data.Default.Strategies.json")
                ?? throw new InvalidOperationException("The embedded default strategies resource was not found.");

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            options.Converters.Add(new PrefixedEnumJsonConverter<IndicatorType>("IndicatorType"));
            options.Converters.Add(new PrefixedEnumJsonConverter<IndicatorValueType>("IndicatorValueType"));

            return await JsonSerializer.DeserializeAsync<List<Strategy.Strategies.Strategy>>(stream, options)
                ?? throw new InvalidDataException("The embedded default strategies resource contains no strategy list.");
        }

        private sealed class PrefixedEnumJsonConverter<TEnum>(string prefix) : JsonConverter<TEnum>
            where TEnum : struct, Enum
        {
            public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                var value = reader.GetString();
                var prefixWithSeparator = $"{prefix}.";
                if (value is null
                    || !value.StartsWith(prefixWithSeparator, StringComparison.Ordinal)
                    || !Enum.TryParse<TEnum>(value[prefixWithSeparator.Length..], out var parsed)
                    || !Enum.IsDefined(parsed))
                {
                    throw new JsonException($"Expected a {typeof(TEnum).Name} value prefixed with '{prefix}'.");
                }

                return parsed;
            }

            public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
            {
                writer.WriteStringValue($"{prefix}.{value}");
            }
        }
    }
}
