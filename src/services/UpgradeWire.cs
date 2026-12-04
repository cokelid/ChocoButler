using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChocoButler
{
    // JSON-lines protocol between the elevated worker and the UI process.
    // Worker -> UI: one serialized UpgradeEvent per line. UI -> Worker: the line "cancel".
    public static class UpgradeWire
    {
        public const string CancelCommand = "cancel";

        private static readonly JsonSerializerOptions Options = new()
        {
            Converters = { new JsonStringEnumConverter() }
        };

        public static string Serialize(UpgradeEvent ev) => JsonSerializer.Serialize(ev, typeof(UpgradeEvent), Options);

        public static UpgradeEvent? Deserialize(string line) => JsonSerializer.Deserialize<UpgradeEvent>(line, Options);
    }
}
