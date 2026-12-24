using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nuvora.Workflows.Engine.Catalog;

/// <summary>Safe YAML scalars use JSON quoting (a YAML subset); output has no environment-dependent metadata or file IO.</summary>
public static class FlowCatalogYamlWriter
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter(allowIntegerValues: false) } };

    public static string Write(FlowCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var output = new StringBuilder("# Generated from module declarations. Regenerate: pwsh scripts/flow-catalog-refresh.ps1\n");
        Render(output, JsonSerializer.SerializeToElement(catalog, Json), 0);
        return output.ToString();
    }

    private static void Render(StringBuilder output, JsonElement node, int indent)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in node.EnumerateObject())
            {
                output.Append(' ', indent).Append(property.Name).Append(':');
                if (property.Name == "classification" && property.Value.ValueKind == JsonValueKind.Null)
                {
                    output.Append(" \"unclassified\"\n");
                }
                else
                {
                    Value(output, property.Value, indent);
                }
            }
        }
        else
        {
            foreach (var item in node.EnumerateArray())
            {
                output.Append(' ', indent).Append('-');
                Value(output, item, indent);
            }
        }
    }
    private static void Value(StringBuilder output, JsonElement value, int indent)
    {
        if (value.ValueKind == JsonValueKind.Object || value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0)
        {
            output.Append('\n');
            Render(output, value, indent + 2);
        }
        else
        {
            output.Append(' ').Append(value.GetRawText()).Append('\n');
        }
    }
}
