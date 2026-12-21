using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

// The list of agents, and what is done to an agent.
public partial class MainWindow
{
    JsonNode? catalog;                 // the answer of "projects"
    JsonNode? opened;                  // the answer of "project", for the open agent
    string project = "", agent = "", chat = "", agentWord = "", rosterPainted = "";
    StackPanel? roster;
    Border? chatStage;

    IEnumerable<JsonNode> Agents => Rows(catalog, "bots");
    JsonNode? OpenAgent => Agents.FirstOrDefault(one => S(one, "id") == agent);
    internal string OpenChatId => chat;

    /// <summary>The agents, with the last one used open.</summary>
    async Task LoadAgents()
    {
        catalog = await Ask("projects");
        if (OpenAgent is null) CloseAgent();
        if (agent != "" || !Agents.Any()) return;
        var last = S(catalog["recent"], "chat");
        var first = Agents.FirstOrDefault(one => last != "" && S(one, "latest_chat") == last) ?? Agents.OrderByDescending(one => S(one, "latest_updated"), StringComparer.Ordinal).First();
        await EnterAgent(S(first, "id"));
    }

    void CloseAgent()
    {
        agent = chat = project = "";
        opened = null;
        ResetChat();
    }

    async Task EnterAgent(string id, string talk = "")
    {
        var row = Agents.First(one => S(one, "id") == id);
        var place = S(row, "project_id");
        var data = await Ask("project", new { project = place, agent = id, direct = true });
        KeepDraft();
        (project, agent, opened) = (place, id, data);
        var last = S(row, "latest_chat");
        chat = talk != "" ? talk : Rows(data, "chats").Any(one => S(one, "id") == last && !True(one, "archived")) ? last : "";
        ResetChat();
    }

    /// <summary>Opens the conversation, from any area.</summary>
    internal void OpenTalk(string id, string talk) => Run(async () =>
    {
        if (Agents.All(one => S(one, "id") != id)) catalog = await Ask("projects");
        if (Agents.All(one => S(one, "id") != id)) { Say("Este agente não está mais disponível."); return; }
        if (!await LeaveNotes()) return;
        await EnterAgent(id, talk);
        area = "agents";
        ShowArea();
    });

    void AgentsPage()
    {
        rosterPainted = "";
        roster = new StackPanel { Spacing = 2 };
        var search = Field("Buscar agentes", agentWord);
        search.TextChanged += (_, _) => { agentWord = search.Text ?? ""; PaintRoster(); };
        var add = IconButton("plus", "Novo agente", () => AgentSheet(), 34);
        add.Margin = new Thickness(6, 0, 0, 0);
        var head = Line(search, IconButton("laptop", "Agentes remotos", () => Go("devices"), 34), add);
        head.Margin = new Thickness(12, 12, 12, 8);
        chatStage = new Border();
        stage.Child = Beside(head, roster, chatStage, 272);
        PaintRoster();
        PaintChat();
        Run(ReadChat);
    }

    /// <summary>A list at the left, with what stays on top of it, and the page.</summary>
    static Control Beside(Control head, Control list, Control page, double width)
    {
        var side = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        side.Children.Add(head);
        side.Children.Add(new ScrollViewer { Content = list, Padding = new Thickness(8, 0, 8, 8) });
        var left = new Border { Width = width, Child = side, Background = Tone("Pane"), BorderBrush = Tone("Edge"), BorderThickness = new Thickness(0, 0, 1, 0) };
        DockPanel.SetDock(left, Dock.Left);
        return new DockPanel { Children = { left, page } };
    }

    void PaintRoster()
    {
        if (roster is null) return;
        var state = agent + "\n" + agentWord + "\n" + catalog?["bots"]?.ToJsonString();
        if (state == rosterPainted) return;
        rosterPainted = state;
        roster.Children.Clear();
        foreach (var row in Agents.Where(one => Found(S(one, "name"), agentWord.Trim())).OrderByDescending(one => S(one, "latest_updated") == "").ThenByDescending(one => S(one, "latest_updated"), StringComparer.Ordinal))
        {
            var id = S(row, "id");
            var time = Text(When(S(row, "latest_updated")), 12, "Muted");
            time.Margin = new Thickness(8, 0, 0, 0);
            var last = True(row, "latest_active") ? "Trabalhando…" : S(row, "latest_preview") is { Length: > 0 } said ? said.ReplaceLineEndings(" ") : "Nova conversa";
            var face = Face(id, 38);
            face.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(face, Dock.Left);
            var line = new DockPanel { Children = { face, Down(2, Line(Text(S(row, "name"), 14, strong: true), time), Text(last, 12.5, "Muted")) } };
            var button = RowButton(line, S(row, "name"), () => Run(async () =>
            {
                if (agent == id) return;
                await EnterAgent(id);
                PaintRoster();
                PaintChat();
                await ReadChat();
            }), id == agent);
            button.Padding = new Thickness(8);
            button.ContextFlyout = AgentMenu(row);
            roster.Children.Add(button);
        }
        if (roster.Children.Count == 0 && agentWord != "") roster.Children.Add(Empty("search", "Nada encontrado", "Nenhum agente com esse nome."));
    }

    MenuFlyout AgentMenu(JsonNode row)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(Choice("Ajustes do agente", "gear", () => Run(async () =>
        {
            var data = await Ask("project", new { project = S(row, "project_id"), agent = S(row, "id"), direct = true });
            AgentSettings(Rows(data, "profiles").First(one => S(one, "id") == S(row, "id")), data);
        })));
        menu.Items.Add(Choice("Mover para a Lixeira", "trash", () => TrashAgent(row)));
        return menu;
    }

    void TrashAgent(JsonNode row)
    {
        var id = S(row, "id");
        async Task Again() { await LoadAgents(); if (area == "agents") ShowArea(); }
        Confirm($"Mover “{S(row, "name")}” para a Lixeira?", "As conversas vão junto, e você pode restaurar em Configurações. Os arquivos do projeto não mudam.", "Mover para a Lixeira", async () =>
        {
            await Ask("trash-agent", new { agent = id });
            if (agent == id) CloseAgent();
            await Again();
            Say(S(row, "name") + " foi para a Lixeira.", "Desfazer", () => Run(async () => { await Ask("restore", new { id }); await Again(); }));
        });
    }

    static TextBox Purpose(string text)
    {
        var field = Field("O que este agente faz e como deve responder", text, many: true);
        field.Height = 116;
        field.VerticalContentAlignment = VerticalAlignment.Top;
        return field;
    }

    void AgentSettings(JsonNode profile, JsonNode data)
    {
        string provider = S(profile, "provider"), model = S(profile, "model"), mode = S(profile, "default_mode");
        var name = Field("Nome do agente", S(profile, "name"));
        var purpose = Purpose(S(profile, "instructions"));
        var models = Rows(Rows(data, "ais").FirstOrDefault(one => S(one, "provider") == provider), "models").Select(one => (S(one, "id"), S(one, "name")));
        async Task Save()
        {
            await Ask("edit-agent", new
            {
                project = S(profile, "project_id"), agent = S(profile, "id"), revision = profile["revision"]!.GetValue<int>(), name = name.Text?.Trim() ?? "", model,
                instructions = purpose.Text ?? "", default_mode = mode, effort = S(profile, "effort"), notify = True(profile, "notify")
            });
            CloseSheet();
            KeepDraft();
            catalog = await Ask("projects");
            if (agent == S(profile, "id"))
            {
                opened = await Ask("project", new { project, agent, direct = true });
                chosenMode = chosenModel = chosenProfile = "";
            }
            if (area == "agents") ShowArea();
        }
        Sheet("Ajustes do agente", Down(14, Titled("Nome", name), Titled("Instruções", purpose),
            Titled("Modelo do " + Provider(provider), Select("Modelo", [("", "Padrão"), .. models], model, value => model = value)),
            Titled("Arquivos do projeto", Select("Permissão padrão", [("read-only", "Somente leitura"), ("write", "Pode alterar arquivos")], mode, value => mode = value), "Vale para as próximas mensagens. Você também escolhe em cada pedido.")),
            Press("Cancelar", CloseSheet), Press("Salvar", () => Run(Save), "solid"));
    }

    internal void AgentSheet()
    {
        string ai = S(catalog, "newProvider") is { Length: > 0 } usual ? usual : "claude", folder = "", request = Guid.NewGuid().ToString();
        var name = Field("Nome do agente");
        var purpose = Purpose("");
        var where = Text("Nenhuma, para uso geral", 13, "Muted");
        where.MaxWidth = 280;
        var pick = Press("Escolher pasta…", () => Run(async () =>
        {
            var found = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Pasta do projeto", AllowMultiple = false });
            if (found.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
            folder = where.Text = path;
            ToolTip.SetTip(where, path);
        }), "line");
        async Task Create()
        {
            if (string.IsNullOrWhiteSpace(name.Text)) { name.Focus(); Say("Dê um nome ao agente."); return; }
            var made = await Ask("add-agent", new { workspace = S(Rows(catalog, "workspaces").First(), "id"), name = name.Text.Trim(), provider = ai, path = folder, instructions = purpose.Text ?? "", model = "", effort = "", request });
            CloseSheet();
            catalog = await Ask("projects");
            await EnterAgent(S(made, "id"));
            if (area == "agents") ShowArea();
        }
        Sheet("Novo agente", Down(14, Titled("Nome", name), Titled("IA", Select("IA", [("claude", "Claude"), ("codex", "Codex")], ai, value => ai = value)),
            Titled("Pasta do projeto", Across(10, pick, where)), Titled("Instruções (opcional)", purpose)),
            Press("Cancelar", CloseSheet), Press("Criar agente", () => Run(Create), "solid"));
        Dispatcher.UIThread.Post(() => name.Focus());
    }
}
