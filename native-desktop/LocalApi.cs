using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;

namespace OpusAgent.Native;
public sealed class LocalApi : IDisposable
{
 private readonly HttpClient client = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(90) };
 public async Task Connect(string launcher)
 {
  var config = JsonNode.Parse(await File.ReadAllTextAsync(launcher))!;
  var python = config["python"]!.GetValue<string>();
  var script = config["script"]!.GetValue<string>();
  if (!File.Exists(python) || !File.Exists(script)) throw new IOException("O serviço local não está instalado neste caminho.");
  var start = new ProcessStartInfo(python) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(script)! };
  foreach (var argument in new[] {script, "--launch", "--no-open", "--policy", config["policy"]!.GetValue<string>()}) start.ArgumentList.Add(argument);
  start.Environment["PYTHONUTF8"] = "1";
  using var process = Process.Start(start) ?? throw new IOException("Não foi possível iniciar o serviço.");
  var stdout = process.StandardOutput.ReadToEndAsync();
  var stderr = process.StandardError.ReadToEndAsync();
  using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
  try { await process.WaitForExitAsync(timeout.Token); }
  catch (OperationCanceledException) { process.Kill(); throw new IOException("O serviço demorou para iniciar. Tente novamente."); }
  if (process.ExitCode != 0) { await stderr; throw new IOException("O serviço local não iniciou. Verifique a instalação."); }
  Configure(JsonNode.Parse(await stdout)!["url"]!.GetValue<string>());
 }
 public void Configure(string url)
 {
  var uri = new Uri(url);
  if (uri.Scheme != "http" || uri.Host != "127.0.0.1" || !uri.Fragment.StartsWith("#token=")) throw new IOException("Endereço do serviço local inválido.");
  client.BaseAddress = new Uri(uri.GetLeftPart(UriPartial.Authority));
  client.DefaultRequestHeaders.Add("X-Coding-Opus-Token", Uri.UnescapeDataString(uri.Fragment[7..].Split('&')[0]));
 }
 public async Task<JsonNode> Call(string path, object? data = null, bool retryRead = false)
 {
  var body=data is null?null:System.Text.Json.JsonSerializer.Serialize(data);
  for(int attempt=0;;attempt++){
   try{
    using var response = body is null ? await client.GetAsync(path) : await client.PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json"));
    var result = JsonNode.Parse(await response.Content.ReadAsStringAsync()) ?? new JsonObject();
    if (!response.IsSuccessStatusCode || result["ok"]?.ToString() == "false") throw new IOException(result["error"]?.ToString() ?? "Não foi possível concluir a operação.");
    return result;
   }catch(HttpRequestException)when((body is null||retryRead)&&attempt<2){await Task.Delay(150*(attempt+1));}
  }
 }
 public void Dispose() => client.Dispose();
}
