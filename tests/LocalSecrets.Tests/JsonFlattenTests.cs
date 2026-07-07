using System.Text.Json;

namespace LocalSecrets.Tests;

/// <summary>
/// Tests the JSON flattening logic used by the CLI importer.
/// </summary>
public sealed class JsonFlattenTests
{
    [Fact]
    public void FlattenJson_FlatDictionary_ReturnsSameKeys()
    {
        var json = """{"ApiKey":"sk-abc","ConnStr":"Server=localhost"}""";

        var result = FlattenJson(json);

        Assert.Equal(2, result.Count);
        Assert.Equal("sk-abc", result["ApiKey"]);
        Assert.Equal("Server=localhost", result["ConnStr"]);
    }

    [Fact]
    public void FlattenJson_NestedObject_FlattensWithColons()
    {
        var json = """
        {
            "Logging": {
                "LogLevel": {
                    "Default": "Information",
                    "Microsoft": "Warning"
                }
            },
            "AllowedHosts": "*"
        }
        """;

        var result = FlattenJson(json);

        Assert.Equal(3, result.Count);
        Assert.Equal("Information", result["Logging:LogLevel:Default"]);
        Assert.Equal("Warning", result["Logging:LogLevel:Microsoft"]);
        Assert.Equal("*", result["AllowedHosts"]);
    }

    [Fact]
    public void FlattenJson_AppsettingsStyle_PreservesAllValues()
    {
        var json = """
        {
            "ConnectionStrings": {
                "DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=MyDb;",
                "Redis": "localhost:6379"
            },
            "Jwt": {
                "Issuer": "MyApp",
                "Audience": "MyApp.Users",
                "ExpiryMinutes": 60
            },
            "FeatureFlags": {
                "EnableNewUi": true,
                "EnableCache": false
            }
        }
        """;

        var result = FlattenJson(json);

        Assert.Equal(7, result.Count);
        Assert.Equal("Server=(localdb)\\mssqllocaldb;Database=MyDb;", result["ConnectionStrings:DefaultConnection"]);
        Assert.Equal("localhost:6379", result["ConnectionStrings:Redis"]);
        Assert.Equal("MyApp", result["Jwt:Issuer"]);
        Assert.Equal("MyApp.Users", result["Jwt:Audience"]);
        Assert.Equal("60", result["Jwt:ExpiryMinutes"]);
        Assert.Equal("true", result["FeatureFlags:EnableNewUi"]);
        Assert.Equal("false", result["FeatureFlags:EnableCache"]);
    }

    [Fact]
    public void FlattenJson_Array_SerializesBackToJson()
    {
        var json = """{"CorsOrigins":["http://localhost:3000","https://myapp.com"]}""";

        var result = FlattenJson(json);

        Assert.Single(result);
        Assert.Contains("http://localhost:3000", result["CorsOrigins"]);
        Assert.Contains("https://myapp.com", result["CorsOrigins"]);
    }

    [Fact]
    public void FlattenJson_NullValue_BecomesEmptyString()
    {
        var json = """{"OptionalSetting":null,"RealSetting":"value"}""";

        var result = FlattenJson(json);

        Assert.Equal(2, result.Count);
        Assert.Equal("", result["OptionalSetting"]);
        Assert.Equal("value", result["RealSetting"]);
    }

    [Fact]
    public void FlattenJson_BooleanValues_ConvertedToString()
    {
        var json = """{"Enabled":true,"Disabled":false}""";

        var result = FlattenJson(json);

        Assert.Equal("true", result["Enabled"]);
        Assert.Equal("false", result["Disabled"]);
    }

    [Fact]
    public void FlattenJson_NumberValues_PreservedAsString()
    {
        var json = """{"Port":8080,"Timeout":30.5,"MaxRetries":3}""";

        var result = FlattenJson(json);

        Assert.Equal("8080", result["Port"]);
        Assert.Equal("30.5", result["Timeout"]);
        Assert.Equal("3", result["MaxRetries"]);
    }

    [Fact]
    public void FlattenJson_EmptyObject_ReturnsEmptyDictionary()
    {
        var json = "{}";

        var result = FlattenJson(json);

        Assert.Empty(result);
    }

    [Fact]
    public void FlattenJson_InvalidJson_ThrowsJsonException()
    {
        var json = "{not valid json}";

        Assert.ThrowsAny<JsonException>(() => FlattenJson(json));
    }

    // Same flattening logic as the CLI uses
    private static Dictionary<string, string> FlattenJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, string>();
        FlattenElement(doc.RootElement, "", result);
        return result;
    }

    private static void FlattenElement(JsonElement element, string prefix, Dictionary<string, string> result)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    var key = string.IsNullOrEmpty(prefix) ? property.Name : $"{prefix}:{property.Name}";
                    FlattenElement(property.Value, key, result);
                }
                break;

            case JsonValueKind.Array:
                result[prefix] = JsonSerializer.Serialize(element);
                break;

            case JsonValueKind.String:
                result[prefix] = element.GetString()!;
                break;

            case JsonValueKind.Number:
                result[prefix] = element.GetRawText();
                break;

            case JsonValueKind.True:
                result[prefix] = "true";
                break;

            case JsonValueKind.False:
                result[prefix] = "false";
                break;

            case JsonValueKind.Null:
                result[prefix] = "";
                break;
        }
    }
}
