using System.Text.Json.Nodes;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task<JsonNode> Library(object data)
 {
  var body=System.Text.Json.JsonSerializer.SerializeToNode(data)!.AsObject();
  return (await api.Call("/api/library",body,retryRead:S(body,"action") is "list" or "read" or "map"))["value"] ?? new JsonObject();
 }
}
