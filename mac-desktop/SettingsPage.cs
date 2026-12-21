using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

// The choices of the app, the AIs of this Mac and the Trash.
public partial class MainWindow
{
    internal static string Version => typeof(MainWindow).Assembly.GetName().Version!.ToString(3);

    static Control Group(StackPanel page, string title)
    {
        var head = Text(title, 15, strong: true);
        head.Margin = new Thickness(2, page.Children.Count == 0 ? 0 : 18, 0, 2);
        page.Children.Add(head);
        var lines = new StackPanel();
        page.Children.Add(Card(lines, "Surface", 0, 12));
        return lines;
    }
    static void Setting(Control group, string name, string detail, params Control[] right)
    {
        var lines = (StackPanel)group;
        var words = Down(2, Text(name, 14));
        if (detail != "") words.Children.Add(Text(detail, 12.5, "Muted", wrap: true));
        words.Margin = new Thickness(0, 0, 14, 0);
        words.VerticalAlignment = VerticalAlignment.Center;
        lines.Children.Add(new Border { Child = Line(words, Across(6, right)), Padding = new Thickness(16, 11), BorderBrush = Tone("Edge"), BorderThickness = new Thickness(0, lines.Children.Count == 0 ? 0 : 1, 0, 0) });
    }

    async Task SettingsPage()
    {
        var (page, content) = Column("Configurações");
        stage.Child = page;
        var limits = await Ask("limits");
        var trash = await Ask("trash");
        if (stage.Child != page) return;

        var look = Group(content, "Aparência");
        Setting(look, "Tema", "", Select("Tema", [("system", "Igual ao do Mac"), ("light", "Claro"), ("dark", "Escuro")], Look.Mode, Look.Choose));

        var minds = Group(content, "IAs");
        Setting(minds, "Procurando neste Mac…", "");

        Control Saved(string name, string key, params (string, string)[] options) => Select(name, options, S(limits, key), value => Run(async () => { await Ask("limits", new JsonObject { [key] = value }); if (key == "new_provider") catalog = await Ask("projects"); }));
        var work = Group(content, "Trabalho");
        Setting(work, "IA dos novos agentes", "", Select("IA dos novos agentes", [("claude", "Claude"), ("codex", "Codex")], S(limits, "new_provider") is { Length: > 0 } usual ? usual : "claude", value => Run(async () => { await Ask("limits", new { new_provider = value }); catalog = await Ask("projects"); })));
        Setting(work, "Leituras ao mesmo tempo", "Pedidos que só leem podem andar juntos no mesmo projeto.", Saved("Leituras ao mesmo tempo", "parallel_reads", [.. Enumerable.Range(1, 6).Select(count => (count.ToString(), count == 1 ? "Uma por vez" : count + " leituras"))]));
        Setting(work, "Quando a cota acabar", "", Saved("Quando a cota acabar", "on_limit", ("ask", "Perguntar antes de trocar"), ("switch", "Continuar com a outra IA")));

        var bin = Group(content, "Lixeira");
        Setting(bin, "Apagar de vez depois de", "", Saved("Prazo da Lixeira", "trash_days", ("7", "7 dias"), ("30", "30 dias"), ("90", "90 dias"), ("0", "Só quando eu apagar")));
        foreach (var item in Rows(trash, "items")) TrashLine(bin, item);

        var about = Group(content, "Sobre");
        Setting(about, "Alvis para macOS", "Versão " + Version);
        Setting(about, "Dados", "Conversas e agentes ficam neste Mac.", Press("Mostrar no Finder", () => Reveal(Path.GetDirectoryName(Service.Policy)!), "line"));

        await PaintMinds(minds, page);
    }

    void TrashLine(Control bin, JsonNode item)
    {
        string id = S(item, "id"), name = S(item, "name");
        var kind = S(item, "kind") switch { "agent" => "Agente", "chat" => "Conversa", _ => "Perfil" };
        var left = S(item, "daysLeft") is { Length: > 0 } days ? days == "1" ? " · 1 dia restante" : $" · {days} dias restantes" : "";
        Setting(bin, name, kind + left,
            Press("Restaurar", () => Run(async () => { await Ask("restore", new { id }); await LoadAgents(); Say($"“{name}” voltou."); if (area == "settings") await SettingsPage(); }), "line"),
            IconButton("trash", "Apagar de vez " + name, () => Confirm($"Apagar “{name}” de vez?", "As conversas são apagadas deste Mac e não podem ser recuperadas.", "Apagar de vez", async () =>
            {
                await Ask("purge", new { id });
                if (area == "settings") await SettingsPage();
            })));
    }

    /// <summary>The programs of the AIs. The login belongs to them: the app never asks for a password.</summary>
    async Task PaintMinds(Control minds, Control page)
    {
        JsonNode programs;
        try { programs = await api.Call("/api/clis"); }
        catch (Exception e) when (Expected(e)) { programs = new JsonObject(); }
        if (stage.Child != page) return;
        ((StackPanel)minds).Children.Clear();
        foreach (var (id, install, login) in new[] { ("claude", "curl -fsSL https://claude.ai/install.sh | bash", "claude auth login"), ("codex", "npm install -g @openai/codex", "codex login") })
        {
            var found = Rows(programs, "clis").FirstOrDefault(one => S(one, "id") == id);
            bool here = True(found, "installed"), known = S(found, "loggedIn") != "false";
            var detail = !here ? "Não instalado. Cole o comando no Terminal." : !known ? "Falta entrar na conta. Cole o comando no Terminal." : "Pronto" + (System.Text.RegularExpressions.Regex.Match(S(found, "version"), @"\d+\.\d+\.\d+") is { Success: true } version ? " · " + version.Value : "");
            Control[] right = here && known ? [] : [Press("Copiar comando", () => Run(() => Copy(here ? login : install)), "line")];
            Setting(minds, Provider(id), detail, right);
        }
        Setting(minds, "Instalou ou entrou agora?", "", Press("Verificar de novo", () => Run(() => PaintMinds(minds, page)), "line"));
        JsonNode quota;
        try { quota = await api.Call("/api/agent-usage"); }
        catch (Exception e) when (Expected(e)) { return; }
        if (stage.Child != page) return;
        foreach (var id in new[] { "claude", "codex" })
            foreach (var window in Rows(quota["providers"]?[id], "windows").Where(one => S(one, "remainingPercent") != ""))
            {
                var remains = double.Parse(S(window, "remainingPercent"), CultureInfo.InvariantCulture);
                var bar = new ProgressBar { Minimum = 0, Maximum = 100, Value = remains, Width = 120, MinWidth = 0, Height = 5, Foreground = Tone(remains < 10 ? "Danger" : remains < 25 ? "Warn" : "Good"), Background = Tone("ButtonSurface"), VerticalAlignment = VerticalAlignment.Center };
                Setting(minds, $"Cota do {Provider(id)} · {S(window, "label")}", S(window, "resetsAt") is { Length: > 0 } renews ? "Renova " + Renews(renews) : "", bar, Text($"{remains:0}%", 13, "Muted"));
            }
    }
    static string Renews(string moment)
    {
        if (!DateTimeOffset.TryParse(moment, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)) return "";
        at = at.ToLocalTime();
        return at.Date == DateTime.Today ? $"hoje às {at:HH:mm}" : at.Date == DateTime.Today.AddDays(1) ? $"amanhã às {at:HH:mm}" : $"em {at:dd/MM} às {at:HH:mm}";
    }
}
