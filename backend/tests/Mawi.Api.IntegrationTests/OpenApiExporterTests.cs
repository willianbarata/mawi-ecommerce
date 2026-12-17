using System.Text.Json.Nodes;
using Mawi.Api.IntegrationTests.Infrastructure;

namespace Mawi.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class OpenApiExporterTests(ApiFixture fixture)
{
    [Fact]
    public async Task Export_openapi_json_when_requested()
    {
        var exportPath = Environment.GetEnvironmentVariable("MAWI_EXPORT_OPENAPI_PATH");
        if (string.IsNullOrWhiteSpace(exportPath))
        {
            return;
        }

        var client = fixture.Factory.CreateClient();
        var json = await client.GetStringAsync("/openapi/v1.json");
        var root = JsonNode.Parse(json)!.AsObject();
        root["servers"] = new JsonArray(new JsonObject { ["url"] = "http://localhost:5080" });
        await File.WriteAllTextAsync(exportPath, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
    }
}
