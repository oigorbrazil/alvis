using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

// The open conversation: what was said, what was done and what waits in the queue.
public partial class MainWindow
{
    readonly Dictionary<string, (string State, Control View)> turns = [];
    readonly HashSet<string> unfolded = [];
    readonly List<JsonNode> older = [];
    JsonNode? talk;                                  // the answer of "chat"
    StackPanel? messages, queue;
    ScrollViewer? scroll;
    TextBlock? heading;
    string queuePainted = "", running = "";
    bool moreBefore;
    int chatTurn;                                    // which opening an answer belongs to

    void ResetChat()
    {
        chatTurn++;
        turns.Clear();
        older.Clear();
        attachments.Clear();
        talk = null;
        (chosenMode, chosenModel, chosenProfile, queuePainted, running, sendKey) = ("", "", "", "", "", "");
        moreBefore = false;
        // The field of the conversation that was left must not write over the draft of this one.
        prompt = null;
    }

    internal void NewChat()
    {
        if (agent == "") { AgentSheet(); return; }
        KeepDraft();
        chat = "";
        ResetChat();
        PaintChat();
    }

    void PaintChat()
    {
        if (chatStage is null) return;
        if (OpenAgent is not { } bot)
        {
            var add = Press("Novo agente", AgentSheet, "solid");
            add.HorizontalAlignment = HorizontalAlignment.Center;
            var first = Down(0, Empty("bot", "Crie seu primeiro agente", "Escolha o Claude ou o Codex, dê um nome e diga no que ele ajuda."), add);
            first.VerticalAlignment = VerticalAlignment.Center;
            chatStage.Child = first;
            return;
        }
        heading = Text(ChatTitle(), 12.5, "Muted");
        heading.MaxWidth = 420;
        var face = Face(agent, 32);
        face.Margin = new Thickness(0, 0, 10, 0);
        Button talks = null!, more = null!;
        talks = IconButton("clock", "Conversas", () => TalksMenu(talks));
        more = IconButton("more", "Opções da conversa", () => TalkMenu(more));
        var head = new Border
        {
            Child = Line(Across(0, face, Down(0, Text(S(bot, "name"), 14.5, strong: true), heading)), talks, IconButton("compose", "Nova conversa", NewChat), more),
            Padding = new Thickness(18, 10, 12, 10), BorderBrush = Tone("Edge"), BorderThickness = new Thickness(0, 0, 0, 1)
        };
        messages = new StackPanel { Spacing = 18, MaxWidth = 760, Margin = new Thickness(24, 20) };
        scroll = new ScrollViewer { Content = messages, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        queue = new StackPanel { Spacing = 6, MaxWidth = 760, Margin = new Thickness(24, 0) };
        queuePainted = "";
        var foot = Composer();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        DockPanel.SetDock(queue, Dock.Bottom);
        chatStage.Child = new DockPanel { Children = { head, foot, queue, scroll } };
        PaintTurns(true);
        PaintQueue();
        Dispatcher.UIThread.Post(() => { if (sheets.Children.Count == 0) prompt?.Focus(); });
    }

    string ChatTitle() => chat == "" ? "Nova conversa" : S(Rows(opened, "chats").FirstOrDefault(one => S(one, "id") == chat), "title") is { Length: > 0 } title ? title : "Conversa";

    // --- Reading ---

    async Task ReadChat()
    {
        if (chat == "" || agent == "") return;
        int mine = chatTurn;
        var data = await Ask("chat", new { project, chat, seen = IsActive && area == "agents" });
        if (mine != chatTurn) return;
        bool first = talk is null;
        talk = data;
        if (first) moreBefore = True(data, "hasOlder");
        var before = running;
        running = S(Rows(data, "turns").LastOrDefault(one => Busy(S(one, "state"))), "id");
        if (area != "agents") return;
        PaintTurns(first);
        PaintQueue();
        PaintSend();
        if (before != running && !first) await ReadAgents();
    }

    async Task ReadAgents()
    {
        catalog = await Ask("projects");
        if (agent != "" && OpenAgent is null) { CloseAgent(); await LoadAgents(); if (area == "agents") ShowArea(); return; }
        PaintRoster();
    }

    async Task FollowChat(int count)
    {
        if (running != "" || Rows(talk?["queue"], "items").Any() || count % 4 == 0) await ReadChat();
        if (count % 5 == 0) await ReadAgents();
    }

    void PaintTurns(bool toEnd)
    {
        if (messages is null || scroll is null) return;
        bool near = toEnd || scroll.Offset.Y + scroll.Viewport.Height >= scroll.Extent.Height - 60;
        var all = older.Concat(Rows(talk, "turns")).DistinctBy(one => S(one, "id")).ToList();
        var views = new List<Control>();
        if (moreBefore && all.Count > 0)
        {
            var before = Press("Mensagens anteriores", () => Run(ReadBefore), "");
            before.HorizontalAlignment = HorizontalAlignment.Center;
            views.Add(before);
        }
        foreach (var turn in all)
        {
            var id = S(turn, "id");
            var state = turn.ToJsonString();
            if (!turns.TryGetValue(id, out var known) || known.State != state) turns[id] = known = (state, TurnView(turn));
            views.Add(known.View);
        }
        if (views.Count == 0)
        {
            var hello = Empty("chat", chat == "" ? "Nova conversa" : "Ainda sem mensagens", "Escreva o primeiro pedido para " + S(OpenAgent, "name") + ".");
            hello.Margin = new Thickness(0, 120, 0, 0);
            views.Add(hello);
        }
        // Only what changed is replaced, so what is selected in another message stays selected.
        foreach (var gone in messages.Children.Except(views).ToList()) messages.Children.Remove(gone);
        for (int i = 0; i < views.Count; i++)
        {
            if (i < messages.Children.Count && messages.Children[i] == views[i]) continue;
            if (views[i].Parent is Panel from) from.Children.Remove(views[i]);
            messages.Children.Insert(i, views[i]);
        }
        if (near) Dispatcher.UIThread.Post(() => scroll?.ScrollToEnd(), DispatcherPriority.Background);
    }

    async Task ReadBefore()
    {
        var first = older.Concat(Rows(talk, "turns")).First();
        int mine = chatTurn;
        var data = await Ask("chat", new { project, chat, before = S(first, "id"), seen = false });
        if (mine != chatTurn || scroll is null) return;
        older.InsertRange(0, Rows(data, "turns"));
        moreBefore = True(data, "hasOlder");
        double below = scroll.Extent.Height - scroll.Offset.Y;
        PaintTurns(false);
        scroll.UpdateLayout();
        scroll.Offset = new Vector(0, scroll.Extent.Height - below);
    }

    // --- One request and its answer ---

    Control TurnView(JsonNode turn)
    {
        var id = S(turn, "id");
        var state = S(turn, "state");
        var all = new StackPanel { Spacing = 12 };
        if (S(turn, "prompt") is { Length: > 0 } asked) all.Children.Add(Bubble(asked));
        if (Rows(turn, "attachments").Select(file => S(file, "name")).ToList() is { Count: > 0 } files)
        {
            var names = Text(string.Join(" · ", files), 12.5, "Muted");
            names.HorizontalAlignment = HorizontalAlignment.Right;
            all.Children.Add(names);
        }
        var steps = Rows(turn, "steps").DistinctBy(one => S(one, "id")).ToDictionary(one => S(one, "id"));
        int place = 0;
        foreach (var part in Rows(turn, "flow"))
        {
            place++;
            if (S(part, "text") is { Length: > 0 } said) all.Children.Add(Markdown.Render(said, OpenLink));
            else if (S(part, "steer") is { Length: > 0 } guided) all.Children.Add(Bubble(guided));
            else if (part["compacted"] is not null) all.Children.Add(Text("Conversa resumida", 13, "Muted"));
            else if (S(part, "group") is { Length: > 0 } group)
                all.Children.Add(Steps(part, group, id + ":" + place, (part["steps"] as JsonArray)?.Select(one => steps.GetValueOrDefault(one?.ToString() ?? "")).OfType<JsonNode>().ToList() ?? []));
        }
        if (Rows(turn, "plan").ToList() is { Count: > 0 } plan) all.Children.Add(Plan(plan));
        if (Answer(turn) is { Length: > 0 } answer) all.Children.Add(Markdown.Render(answer, OpenLink));
        foreach (var card in Rows(turn, "questions")) all.Children.Add(Question(id, card));
        if (S(turn, "error") is { Length: > 0 } error) all.Children.Add(Card(Text(error, 13.5, "Danger", wrap: true), "Pane", 12, 10));
        if (Busy(state) && state != "needs_input") all.Children.Add(Text(state == "stopping" ? "Parando…" : "Trabalhando…", 13, "Muted"));
        else if (state == "cancelled") all.Children.Add(Text("Pedido interrompido.", 13, "Muted"));
        else if (Said(turn) is { Length: > 0 } whole && !Busy(state))
        {
            var copy = IconButton("copy", "Copiar resposta", () => Run(() => Copy(whole)), 26);
            copy.Margin = new Thickness(-5, -4, 0, 0);
            all.Children.Add(Across(6, copy, Text(When(S(turn, "created")), 12, "Muted")));
        }
        return all;
    }
    static string Answer(JsonNode turn) => turn["tail"] is { } tail ? tail.ToString() : S(turn, "result") is { Length: > 0 } result ? result : S(turn, "partial");
    static string Said(JsonNode turn) => string.Join("\n\n", Rows(turn, "flow").Select(part => S(part, "text")).Append(Answer(turn)).Where(text => text != ""));

    static Control Bubble(string text) => new Border
    {
        Background = Tone("Bubble"), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 9), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Right,
        Child = new SelectableTextBlock { Text = text, FontSize = 14, LineHeight = 21, TextWrapping = TextWrapping.Wrap, Foreground = Tone("Ink"), SelectionBrush = Tone("Selection") }
    };

    Control Steps(JsonNode part, string caption, string key, List<JsonNode> steps)
    {
        int Whole(string name) => int.TryParse(S(part, name), out var value) ? value : 0;
        int wrong = Whole("problems");
        var words = Text(caption + (wrong == 0 ? "" : $" · {wrong} não {(wrong == 1 ? "concluído" : "concluídos")}"), 13.5, "Muted");
        words.MaxWidth = 520;
        var line = Across(8, words);
        if (Whole("added") > 0) line.Children.Add(Text("+" + Whole("added"), 13, "Good"));
        if (Whole("removed") > 0) line.Children.Add(Text("−" + Whole("removed"), 13, "Danger"));
        if (steps.Count == 0) return line;
        var mark = new Border { Child = Icon("chevron", 12) };
        line.Children.Add(mark);
        var list = new StackPanel { Spacing = 6, Margin = new Thickness(2, 6, 0, 0) };
        void Turn(bool open) { list.IsVisible = open; mark.RenderTransform = open ? new RotateTransform(90) : null; }
        Turn(unfolded.Contains(key));
        foreach (var step in steps)
        {
            var icon = Icon(S(step, "kind") switch
            {
                "read" => "file", "list" => "folder", "search" => "search", "edit" or "write" => "pencil", "delete" => "trash", "run" => "terminal",
                "web" => "globe", "agent" => "bot", "ask" => "chat", "memory" => "book", _ => "plug"
            }, 14);
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 2, 9, 0);
            DockPanel.SetDock(icon, Dock.Left);
            var what = Text((S(step, "text") + " " + S(step, "detail")).Trim(), 13, S(step, "state") is "failed" or "denied" ? "Danger" : "Muted", wrap: true);
            list.Children.Add(new DockPanel { Children = { icon, what } });
        }
        var fold = Press(line, caption, () =>
        {
            if (!unfolded.Remove(key)) unfolded.Add(key);
            Turn(unfolded.Contains(key));
        });
        fold.Padding = new Thickness(6, 3);
        fold.Margin = new Thickness(-7, 0, 0, 0);
        fold.HorizontalAlignment = HorizontalAlignment.Left;
        return new StackPanel { Children = { fold, list } };
    }

    /// <summary>The list that the agent keeps of its own work.</summary>
    static Control Plan(List<JsonNode> plan)
    {
        var list = new StackPanel { Spacing = 7 };
        foreach (var task in plan)
        {
            var state = S(task, "state");
            var tone = state == "doing" ? "Ink" : "Muted";
            var icon = Icon(state == "done" ? "check" : state == "doing" ? "play" : "minus", 14, Tone(tone));
            icon.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(icon, Dock.Left);
            list.Children.Add(new DockPanel { Children = { icon, Text(S(task, "text"), 13.5, tone, wrap: true) } });
        }
        var card = Card(list, "Surface", 14);
        AutomationProperties.SetName(card, $"Tarefas do agente: {plan.Count(task => S(task, "state") == "done")} de {plan.Count}");
        return card;
    }

    /// <summary>The agent waits for the person: a question, or a request to change something.</summary>
    Control Question(string turn, JsonNode card)
    {
        var (here, conversation, id) = (project, chat, S(card, "id"));
        async Task Reply(Dictionary<string, string>? answers)
        {
            var body = new JsonObject { ["project"] = here, ["chat"] = conversation, ["request"] = turn, ["interaction"] = id };
            if (answers is null) body["cancelled"] = true; else body["answers"] = System.Text.Json.JsonSerializer.SerializeToNode(answers);
            await Ask("answer", body);
            await ReadChat();
        }
        var content = new StackPanel { Spacing = 12 };
        bool open = S(card, "state") == "pending";
        var questions = Rows(card, "questions").ToList();
        WrapPanel Options(JsonNode question, Func<string, string> look, Action<string> choose)
        {
            var row = new WrapPanel();
            foreach (var option in Rows(question, "options").Select(one => one.ToString()))
            {
                var button = Press(option, () => choose(option), look(option));
                button.Margin = new Thickness(0, 0, 8, 4);
                row.Children.Add(button);
            }
            return row;
        }
        if (S(card, "kind") == "approval")
        {
            var parts = S(questions.FirstOrDefault(), "question").Split("\n\n", 2);
            content.Children.Add(Text(parts[0], 14, strong: true, wrap: true));
            if (parts.Length > 1) content.Children.Add(new ScrollViewer { MaxHeight = 200, Content = Text(parts[1], 13, "Muted", wrap: true) });
            if (open)
            {
                // The last option is the refusal.
                var options = Rows(questions[0], "options").Select(one => one.ToString()).ToList();
                content.Children.Add(Options(questions[0], option => option == options[0] ? "solid" : "soft", option => Run(() => Reply(option == options[^1] ? null : new() { ["choice"] = option }))));
            }
            else content.Children.Add(Text(True(card, "cancelled") ? "Você recusou." : S(card["answers"], "choice") != "" ? "Você permitiu." : "Encerrado sem resposta.", 12.5, "Muted"));
            return Card(content, "Pane");
        }
        var given = new Dictionary<string, TextBox>();
        foreach (var question in questions)
        {
            var key = S(question, "id");
            content.Children.Add(Text(S(question, "question"), 14, strong: true, wrap: true));
            if (!open)
            {
                content.Children.Add(Text(S(card["answers"], key) is { Length: > 0 } said ? said : True(card, "cancelled") ? "Pergunta recusada." : "Encerrada sem resposta.", 13, "Muted", wrap: true));
                continue;
            }
            var field = given[key] = Field("Sua resposta");
            if (Rows(question, "options").Any()) content.Children.Add(Options(question, _ => "line", option => field.Text = option));
            content.Children.Add(field);
        }
        if (open)
            content.Children.Add(Across(8, Press("Responder", () =>
            {
                var answers = given.ToDictionary(one => one.Key, one => one.Value.Text?.Trim() ?? "");
                if (answers.ContainsValue("")) Say("Responda a todas as perguntas."); else Run(() => Reply(answers));
            }, "solid"), Press("Recusar", () => Run(() => Reply(null)))));
        return Card(content, "Pane");
    }

    // --- The queue ---

    void PaintQueue()
    {
        if (queue is null) return;
        var data = talk?["queue"];
        var state = data?.ToJsonString() ?? "";
        if (state == queuePainted) return;
        queuePainted = state;
        queue.Children.Clear();
        var items = Rows(data, "items").ToList();
        bool paused = True(data, "paused");
        if (items.Count == 0 && !paused) return;
        var (here, conversation) = (project, chat);
        Func<Task> Do(string operation, string delivery = "") => async () =>
        {
            var body = new JsonObject { ["project"] = here, ["chat"] = conversation, ["operation"] = operation };
            if (delivery != "") body["delivery"] = delivery;
            await Ask("queue", body);
            await ReadChat();
        };
        if (paused || items.Any(one => S(one, "state") != "steering"))
            queue.Children.Add(Line(Text(paused ? "Fila pausada" : "Na fila", 12.5, "Muted"), Press(paused ? "Retomar" : "Pausar", () => Run(Do(paused ? "resume" : "pause")), "")));
        foreach (var item in items)
        {
            var id = S(item, "id");
            var kind = S(item, "state");
            var detail = S(item, "error") is { Length: > 0 } error ? error : kind == "steering" ? "A caminho: o agente lê no próximo passo"
                : S(item, "limit") is { Length: > 0 } limit ? "Aguardando a cota do " + Provider(limit) : S(item, "mode") == "write" ? "Pode alterar arquivos" : "Somente leitura";
            var tools = new List<Control>();
            if (kind == "queued" && True(item, "guides")) tools.Add(Press("Orientar", () => Run(Do("steer", id)), ""));
            if (kind == "queued" && !True(item, "urgent")) tools.Add(Press("Enviar agora", () => SendNow(item, Do("now", id)), ""));
            if (kind is not ("queued" or "steering")) tools.Add(Press("Tentar de novo", () => Run(Do("retry", id)), ""));
            if (kind != "steering") tools.Add(IconButton("close", "Tirar da fila", () => Run(Do("cancel", id)), 28));
            queue.Children.Add(Card(Line(Down(1, Text(S(item, "prompt").ReplaceLineEndings(" "), 13.5), Text(detail, 12, "Muted")), [.. tools]), "Pane", 9, 11));
        }
    }

    void SendNow(JsonNode item, Func<Task> work)
    {
        // The agent may be answering in other conversations: stopping them is never a surprise.
        var others = Rows(item, "stops").Where(one => S(one, "chat") != chat).Select(one => "“" + S(one, "title") + "”").ToList();
        if (others.Count == 0) Run(work);
        else Confirm("Parar e enviar agora?", $"Há trabalho em andamento em {string.Join(" e ", others)}. Ele será interrompido.", "Enviar agora", work);
    }
}
