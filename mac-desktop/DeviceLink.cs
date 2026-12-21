using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

internal static class DeviceLink
{
    static Process StartClient(ProcessStartInfo start)
    {
        try { return Process.Start(start) ?? throw new IOException("Não foi possível iniciar a conexão."); }
        catch (System.ComponentModel.Win32Exception e) { throw new IOException("Não foi possível abrir o Python. Reinicie o Alvis.", e); }
    }

    internal static async Task<JsonNode> Request(object request, CancellationToken token, Action<string>? progress)
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Service.Script)!, "../../.."));
        var script = Path.Combine(root, "mobile", "mac_client.py");
        if (!File.Exists(script)) script = Path.Combine(root, "mac-desktop", "mac_client.py");
        if (!File.Exists(script)) throw new IOException("O componente Dispositivos não está instalado.");
        var start = new ProcessStartInfo(Service.Python)
        {
            WorkingDirectory = Path.GetDirectoryName(script)!,
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var arg in new[] { "-I", "-B", "-X", "utf8", "-u", script }) start.ArgumentList.Add(arg);
        start.Environment["OPUS_MOBILE_POLICY"] = Service.Policy;
        using var child = StartClient(start);
        try
        {
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request));
            using var cancel = token.Register(() => { try { child.StandardInput.Close(); } catch (IOException) { } });
            while (await child.StandardOutput.ReadLineAsync(token) is string line)
            {
                var reply = JsonNode.Parse(line) ?? throw new IOException("Resposta vazia do computador.");
                if (S(reply,"error") is { Length: > 0 } error) throw new IOException(error);
                var state = S(reply,"state");
                if (!True(reply,"done")) { progress?.Invoke(state); continue; }
                if (state is "" or "Pronto" or "Concluída") return reply;
                throw new IOException(S(reply,"text") is { Length: > 0 } why ? why : "Pedido " + state.ToLowerInvariant() + " no Windows.");
            }
            throw new IOException("Sem resposta. Confira a permissão do projeto no Windows e tente de novo.");
        }
        finally
        {
            child.StandardInput.Close();
            using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try { await child.WaitForExitAsync(grace.Token); }
            catch (OperationCanceledException) { if (!child.HasExited) child.Kill(); }
        }
    }
}
