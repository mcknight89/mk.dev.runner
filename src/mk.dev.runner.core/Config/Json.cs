using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using mk.helpers;

namespace mk.dev.runner.core.Config
{
    internal static class Json
    {
        public static readonly JsonSerializerOptions Options = new()
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        };

        public static JsonObject ReadObject(string path, bool missingIsEmpty)
        {
            if (!File.Exists(path))
            {
                if (missingIsEmpty)
                    return "".ParseJsonObject();
                throw new FileNotFoundException($"File not found: {path}", path);
            }
            try
            {
                return File.ReadAllText(path).ParseJsonObject();
            }
            catch (JsonException e) when (e.Message == "The JSON is not an object")
            {
                throw new InvalidDataException($"{Path.GetFileName(path)} is not a JSON object.");
            }
        }

        public static bool HasComments(string path)
        {
            try
            {
                return File.ReadAllText(path).HasJsonComments();
            }
            catch (IOException)
            {
                return false;
            }
        }

        public static void WriteObject(string path, JsonObject obj)
        {
            FileHelper.WriteAllTextAtomic(path, obj.ToJsonString(Options) + Environment.NewLine);
        }
    }
}
