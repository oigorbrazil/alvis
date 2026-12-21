using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

// The field of the conversation, and the menus about the conversation itself.
public partial class MainWindow
{
    readonly Dictionary<string, string> drafts = [];
    readonly List<JsonNode> attachments = [];
    TextBox? prompt;
    WrapPanel? chips;
    Button? send, sendLater;
    string chosenMode = "", chosenModel = "", chosenProfile = "", sendKey = "", sendRequest = "";
    bool sending;

    internal TextBox? Prompt => prompt;
    JsonNode? Profile => Rows(opened, "profiles").FirstOrDefault(one => S(one, "id") == agent);
    JsonNode? Executor => Rows(opened, "profiles").FirstOrDefault(one => S(one, "id") == chosenProfile) ?? Profile;
    string Mode => chosenMode != "" ? chosenMode : S(Profile, "default_mode") is { Length: > 0 } usual ? usual : "read-only";
    string Model => chosenModel != "" ? chosenModel : chosenProfile == "" ? S(Profile, "model") : "";
    bool Typed => !string.IsNullOrWhiteSpace(prompt?.Text);
    bool Guides => running != "" && True(talk, "guides") && attachments.Count == 0;

    void KeepDraft() { if (prompt is not null && agent != "") drafts[agent + chat] = prompt.Text ?? ""; }

    Control Composer()
    {
        prompt = new TextBox
        {
            PlaceholderText = "Peça algo a " + S(OpenAgent, "name"), Text = drafts.GetValueOrDefault(agent + chat, ""), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            MinHeight = 44, MaxHeight = 200, FontSize = 14, Padding = new Thickness(16, 13, 16, 4), BorderThickness = new Thickness(0), Background = Brushes.Transparent
        };
        // The box around it already shows where one writes.
        prompt.Resources["TextControlBackgroundFocused"] = prompt.Resources["TextControlBackgroundPointerOver"] = Brushes.Transparent;
        prompt.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
        AutomationProperties.SetName(prompt, "Mensagem");
        // Enter sends and Shift+Enter breaks the line. The field would take the key first, so it is read on the way down.
        prompt.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Meta)) return;
            e.Handled = true;
            Run(() => Send(Guides));
        }, RoutingStrategies.Tunnel);
        prompt.TextChanged += (_, _) => PaintSend();
        chips = new WrapPanel { Margin = new Thickness(12, 10, 12, 0) };
        Button mode = null!, model = null!;
        void Choose(string value) { chosenMode = value; mode.Content = ModeWords(); }
        mode = Press(ModeWords(), "Permissão do pedido", () => Drop(mode, [
            Choice("Somente leitura", "shield", () => Choose("read-only")), Choice("Pode alterar arquivos", "pencil", () => Choose("write"))], PlacementMode.TopEdgeAlignedLeft));
        model = Press(ModelWords(), "Modelo", () => Drop(model, ModelChoices(() => model.Content = ModelWords()), PlacementMode.TopEdgeAlignedLeft));
        send = new Button { Width = 34, Height = 34, Padding = new Thickness(0), CornerRadius = new CornerRadius(17) };
        send.Classes.Add("solid");
        send.Click += (_, _) => Run(() => Typed || running == "" ? Send(Guides) : Stop());
        sendLater = Press("Pôr na fila", () => Run(() => Send(false)), "");
        var right = Across(6, sendLater, send);
        DockPanel.SetDock(right, Dock.Right);
        var tools = new DockPanel { Margin = new Thickness(8, 0, 8, 8), LastChildFill = false, Children = { right, Across(2, IconButton("plus", "Anexar arquivos", () => Run(PickFiles), 32), mode, model) } };
        var box = new Border
        {
            Child = new StackPanel { Children = { chips, prompt, tools } }, Background = Tone("Composer"), BorderBrush = Tone("Edge"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22), MaxWidth = 760, Margin = new Thickness(24, 6, 24, 18)
        };
        DragDrop.SetAllowDrop(box, true);
        box.AddHandler(DragDrop.DropEvent, (_, e) => { if (e.DataTransfer.TryGetFiles() is { } files) Run(() => Attach(Paths(files))); });
        PaintChips();
        PaintSend();
        return box;
    }

    static List<string> Paths(IEnumerable<IStorageItem> files) => files.Select(one => one.TryGetLocalPath()).OfType<string>().Where(File.Exists).ToList();

    Control ModeWords() => Across(6, Icon(Mode == "write" ? "pencil" : "shield", 14), Text(Mode == "write" ? "Pode alterar arquivos" : "Somente leitura", 13, "Muted"));
    Control ModelWords()
    {
        var provider = S(Executor, "provider");
        var name = S(Rows(Rows(opened, "ais").FirstOrDefault(one => S(one, "provider") == provider), "models").FirstOrDefault(one => S(one, "id") == Model), "name");
        return Across(6, Text(name != "" ? name : Model != "" ? Model : Provider(provider), 13, "Muted"), Icon("chevron-down", 12));
    }

    IEnumerable<Control> ModelChoices(Action after)
    {
        foreach (var ai in Rows(opened, "ais"))
        {
            var provider = S(ai, "provider");
            // The other AI answers through its own profile of the same project.
            var by = provider == S(Profile, "provider") ? Profile : Rows(opened, "profiles").FirstOrDefault(one => S(one, "provider") == provider && True(one, "execution_only"));
            if (by is null) continue;
            var group = new MenuItem { Header = Provider(provider) };
            foreach (var (id, name) in Rows(ai, "models").Select(one => (S(one, "id"), S(one, "name"))).Prepend(("", "Padrão")))
            {
                var item = Choice(name, "check", () => { chosenProfile = S(by, "id") == agent ? "" : S(by, "id"); chosenModel = id; after(); });
                if (S(Executor, "id") != S(by, "id") || Model != id) item.Icon = null;
                group.Items.Add(item);
            }
            yield return group;
        }
    }

    void PaintSend()
    {
        if (send is null || sendLater is null) return;
        bool stops = running != "" && !Typed;
        var name = stops ? "Parar" : Guides ? "Orientar o agente" : running != "" ? "Pôr na fila" : "Enviar";
        if (AutomationProperties.GetName(send) != name) send.Content = Icon(stops ? "stop" : "send", 16, Tone("Surface"));
        AutomationProperties.SetName(send, name);
        ToolTip.SetTip(send, name);
        send.IsEnabled = !sending && (stops || Typed);
        sendLater.IsVisible = Typed && Guides;
        if (heading is not null) heading.Text = ChatTitle();
    }

    void PaintChips()
    {
        if (chips is null) return;
        chips.Children.Clear();
        foreach (var file in attachments.ToList())
        {
            var name = S(file, "name");
            var chip = Card(Across(6, Icon("file", 14), Text(name, 12.5), IconButton("close", "Remover " + name, () => { attachments.Remove(file); PaintChips(); PaintSend(); }, 20)), "Surface", 5, 9);
            chip.Margin = new Thickness(0, 0, 6, 4);
            chips.Children.Add(chip);
        }
        chips.IsVisible = attachments.Count > 0;
    }

    async Task PickFiles() => await Attach(Paths(await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Anexar arquivos", AllowMultiple = true })));

    internal async Task Attach(List<string> paths)
    {
        if (paths.Count == 0) return;
        await EnsureChat();
        int mine = chatTurn;
        foreach (var path in paths)
        {
            var added = (await Ask("attach", new { project, chat, path }))["attachment"];
            if (mine != chatTurn || added is null) return;
            attachments.Add(added.DeepClone());
            PaintChips();
            PaintSend();
        }
    }

    /// <summary>A conversation exists only from its first message or file.</summary>
    async Task EnsureChat()
    {
        if (chat != "") return;
        int mine = chatTurn;
        var (home, owner) = (project, agent);
        var made = S(await Ask("new-chat", new { project = home, agent = owner, request = Guid.NewGuid().ToString() }), "id");
        var data = await Ask("project", new { project = home, agent = owner, direct = true });
        if (mine != chatTurn) throw new OperationCanceledException();
        drafts.Remove(agent);
        (chat, opened) = (made, data);
    }

    /// <summary>With "steer", the agent that is working reads the message in its next step.</summary>
    internal async Task Send(bool steer)
    {
        if (sending || !Typed || prompt is null) return;
        var field = prompt;
        var text = field.Text;
        sending = true;
        PaintSend();
        try
        {
            await EnsureChat();
            int mine = chatTurn;
            var command = new JsonObject
            {
                ["project"] = project, ["chat"] = chat, ["profile"] = S(Executor, "id"), ["prompt"] = text, ["model"] = Model, ["mode"] = Mode, ["reset"] = false,
                ["attachments"] = new JsonArray([.. attachments.Select(one => (JsonNode?)JsonValue.Create(S(one, "id")))])
            };
            if (chosenProfile == "" && S(Profile, "effort") is { Length: > 0 } effort) command["effort"] = effort;
            if (steer) command["steer"] = true;
            // A message sent again after a lost answer keeps its number, so that it is not done twice.
            var key = command.ToJsonString();
            if (sendKey != key) (sendKey, sendRequest) = (key, Guid.NewGuid().ToString());
            command["request"] = sendRequest;
            await Ask("send", command);
            if (field.Text == text) field.Text = "";
            if (mine != chatTurn) return;
            sendKey = "";
            attachments.Clear();
            PaintChips();
            await ReadChat();
            PaintTurns(true);
            var data = await Ask("project", new { project, agent, direct = true });
            if (mine == chatTurn) opened = data;
        }
        finally { sending = false; PaintSend(); }
    }

    async Task Stop()
    {
        await Ask("stop", new { project, chat, request = running });
        await ReadChat();
    }

    // --- The conversations of the agent ---

    void TalksMenu(Control from)
    {
        var items = new List<Control>();
        foreach (var row in Rows(opened, "chats").Where(one => !True(one, "archived")).OrderByDescending(one => True(one, "pinned")).ThenByDescending(one => S(one, "updated"), StringComparer.Ordinal).Take(25))
        {
            string id = S(row, "id"), title = S(row, "title");
            items.Add(Choice(title.Length > 48 ? title[..47] + "…" : title, id == chat ? "check" : True(row, "pinned") ? "pin" : "chat", () => Run(() => Switch(id))));
        }
        if (items.Count == 0) items.Add(new MenuItem { Header = "Nenhuma conversa ainda", IsEnabled = false });
        Drop(from, items, PlacementMode.BottomEdgeAlignedRight);
    }

    internal async Task Switch(string id)
    {
        if (id == chat) return;
        KeepDraft();
        chat = id;
        ResetChat();
        PaintChat();
        await ReadChat();
    }

    void TalkMenu(Control from)
    {
        var items = new List<Control>();
        var (here, conversation) = (project, chat);
        async Task Reload() { var data = await Ask("project", new { project, agent, direct = true }); opened = data; PaintSend(); }
        if (Rows(opened, "chats").FirstOrDefault(one => S(one, "id") == chat) is { } row)
        {
            bool pinned = True(row, "pinned");
            items.Add(Choice("Renomear conversa", "pencil", () => AskName("Renomear conversa", "Nome da conversa", S(row, "title"), "Salvar", async title => { await Ask("rename-chat", new { project = here, chat = conversation, title }); await Reload(); })));
            items.Add(Choice(pinned ? "Desafixar" : "Fixar", "pin", () => Run(async () => { await Ask("pin-chat", new { project = here, chat = conversation, pinned = !pinned }); await Reload(); })));
            items.Add(Choice("Arquivar", "archive", () => Run(() => LeaveTalk("archive-chat", new { project = here, chat = conversation, archived = true }, "Conversa arquivada.", "archive-chat", new { project = here, chat = conversation, archived = false }))));
            items.Add(Choice("Mover para a Lixeira", "trash", () => Run(() => LeaveTalk("trash-chat", new { project = here, chat = conversation }, "Conversa na Lixeira.", "restore", new { id = conversation }))));
            items.Add(new Separator());
        }
        if (Profile is { } profile && opened is not null) items.Add(Choice("Ajustes do agente", "gear", () => AgentSettings(profile, opened)));
        Drop(from, items, PlacementMode.BottomEdgeAlignedRight);
    }

    /// <summary>Puts the open conversation away, with the way back.</summary>
    async Task LeaveTalk(string action, object data, string said, string back, object undo)
    {
        var (owner, gone) = (agent, chat);
        await Ask(action, data);
        catalog = await Ask("projects");
        await EnterAgent(owner);
        PaintRoster();
        PaintChat();
        await ReadChat();
        Say(said, "Desfazer", () => Run(async () => { await Ask(back, undo); OpenTalk(owner, gone); }));
    }
}
