using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace Waywo.Erd
{
    /// <summary>Shared JSON settings: camelCase properties and enums, table names in dictionary keys kept as they are.</summary>
    public static class Json
    {
        public static readonly JsonSerializerSettings Settings = Create(Formatting.None);
        public static readonly JsonSerializerSettings Indented = Create(Formatting.Indented);

        public static string Serialize(object value, bool indented = false) =>
            JsonConvert.SerializeObject(value, indented ? Indented : Settings);

        public static T Deserialize<T>(string json) => JsonConvert.DeserializeObject<T>(json, Settings);

        private static JsonSerializerSettings Create(Formatting formatting)
        {
            var naming = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false };
            var settings = new JsonSerializerSettings
            {
                ContractResolver = new DefaultContractResolver { NamingStrategy = naming },
                NullValueHandling = NullValueHandling.Ignore,
                Formatting = formatting
            };
            settings.Converters.Add(new StringEnumConverter(new CamelCaseNamingStrategy()));
            return settings;
        }
    }
}
