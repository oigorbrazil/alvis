using System.Diagnostics;
using System.Text.Json;
using Alvis.Native;

namespace Alvis.Mac;

/// <summary>Finds Python on the Mac and starts the local service that comes inside the app.</summary>
static class Service
{
    internal const string NoPython = "O Alvis precisa do Python 3.9 ou mais novo. Instale com “xcode-select --install” no Terminal, ou pelo site python.org, e tente de novo.";
    internal static string Python = "", Script = "";
    /// <summary>The same place that the service uses on its own (orchestrate.default_policy_path).</summary>
    internal static string Policy
    {
        get
        {
            if (Environment.GetEnvironmentVariable("CODING_OPUS_POLICY") is { Length: > 0 } chosen) return chosen;
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } folder ? folder : Path.Combine(home, ".config");
            return Path.Combine(config, "coding-opus", "orchestrate.json");
        }
    }

    internal static async Task Start(LocalApi api)
    {
        // An app opened by the Finder gets a short PATH, without Homebrew, npm or the programs of the providers.
        if (!OperatingSystem.IsWindows()) Environment.SetEnvironmentVariable("PATH", Join(await ShellPath(), Environment.GetEnvironmentVariable("PATH")));
        // Python would write its cache beside the scripts, and a signed app must not change.
        Environment.SetEnvironmentVariable("PYTHONPYCACHEPREFIX", Path.Combine(Look.Home, "cache"));
        Script = Scripts();
        var ca = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Script)!, "../../../mobile/certifi/cacert.pem"));
        if (OperatingSystem.IsMacOS() && File.Exists(ca) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SSL_CERT_FILE")))
            Environment.SetEnvironmentVariable("SSL_CERT_FILE", ca);
        Python = await FindPython() ?? throw new IOException(NoPython);
        Directory.CreateDirectory(Look.Home);
        var launcher = Path.Combine(Look.Home, "launcher.json");
        await File.WriteAllTextAsync(launcher, JsonSerializer.Serialize(new { python = Python, script = Script, policy = Policy }));
        await api.Connect(launcher);
    }

    static string Scripts()
    {
        // Inside the bundle the programs are in Contents/MacOS and the service in Contents/Resources.
        var here = new DirectoryInfo(AppContext.BaseDirectory);
        foreach (var folder in new[] { Path.Combine(here.FullName, "..", "Resources"), here.FullName })
            if (Path.GetFullPath(Path.Combine(folder, "skills", "coding", "scripts", "editor_server.py")) is var file && File.Exists(file)) return file;
        for (var up = here; up is not null; up = up.Parent)
            if (Path.Combine(up.FullName, "skills", "coding", "scripts", "editor_server.py") is var file && File.Exists(file)) return file;
        throw new IOException("O serviço local não veio neste aplicativo. Instale o Alvis de novo.");
    }

    internal static string Join(params string?[] paths) => string.Join(Path.PathSeparator, paths.SelectMany(path => (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)).Distinct());

    static async Task<string> ShellPath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var usual = string.Join(Path.PathSeparator, "/opt/homebrew/bin", "/usr/local/bin", home + "/.local/bin", home + "/.claude/local", home + "/.npm-global/bin", home + "/.bun/bin");
        var shell = Environment.GetEnvironmentVariable("SHELL") is { Length: > 0 } chosen && File.Exists(chosen) ? chosen : "/bin/zsh";
        const string mark = "__ALVIS_PATH__";  // what the start files of the shell print is not the answer
        var said = await Ask(shell, 6, "-ilc", $"printf '%s%s%s' {mark} \"$PATH\" {mark}");
        var parts = said?.Split(mark);
        return Join(parts is { Length: 3 } ? parts[1] : "", usual);
    }

    static async Task<string?> FindPython()
    {
        var names = OperatingSystem.IsWindows() ? new[] { "python.exe" } : ["python3", "python3.13", "python3.12", "python3.11", "python3.10", "python3.9"];
        foreach (var name in names)
            foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var file = Path.Combine(folder, name);
                // Without the command line tools, /usr/bin/python3 only opens a window that offers to install them.
                if (!File.Exists(file) || OperatingSystem.IsMacOS() && file == "/usr/bin/python3" && await Ask("/usr/bin/xcode-select", 5, "-p") is null) continue;
                if (await Ask(file, 10, "-c", "import sys,sqlite3,ssl;print(sys.version_info>=(3,9))") is { } answer && answer.Trim() == "True") return file;
            }
        return null;
    }

    /// <summary>The answer of a program, or null when it fails or takes too long.</summary>
    static async Task<string?> Ask(string program, int seconds, params string[] words)
    {
        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var word in words) start.ArgumentList.Add(word);
            using var process = Process.Start(start);
            if (process is null) return null;
            process.StandardInput.Close();
            var said = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            try { await process.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException) { process.Kill(true); return null; }
            return process.ExitCode == 0 ? await said : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { return null; }
    }

    internal static void Open(params string[] words)
    {
        var start = OperatingSystem.IsMacOS() ? new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false } : new ProcessStartInfo(words[^1]) { UseShellExecute = true };
        if (OperatingSystem.IsMacOS()) foreach (var word in words) start.ArgumentList.Add(word);
        try { Process.Start(start)?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { throw new IOException("Não foi possível abrir este item."); }
    }
}
