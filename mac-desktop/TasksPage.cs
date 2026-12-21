using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

// What was asked of every agent, by what it needs now.
public partial class MainWindow
{
    static readonly (string Key, string Name)[] sections = [("needs_you", "Precisa de você"), ("working", "Em andamento"), ("waiting", "Na fila"), ("done", "Concluídas"), ("archived", "Arquivadas")];
    JsonNode? taskData;
    StackPanel? taskList;
    string tasksPainted = "", taskAgent = "";
    bool archivedTasks;

    /// <summary>The frame of a page: the title, what it offers and the content, in a column that does not get too wide.</summary>
    static (Control Page, StackPanel Content) Column(string title, params Control[] actions)
    {
        var content = new StackPanel { Spacing = 8 };
        var head = Line(Text(title, 22, strong: true), [.. actions]);
        head.Margin = new Thickness(0, 0, 0, 12);
        var all = new StackPanel { MaxWidth = 860, Margin = new Thickness(32, 26), Children = { head, content } };
        return (new ScrollViewer { Content = all, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }, content);
    }

    async Task TasksPage()
    {
        Button filter = null!;
        filter = Press(FilterWords(), "Filtrar por agente", () => Drop(filter, Rows(taskData, "agents").Select(one => (S(one, "id"), S(one, "name"))).Prepend(("", "Todos os agentes")).Select(one =>
        {
            var item = Choice(one.Item2, "check", () => { taskAgent = one.Item1; filter.Content = FilterWords(); tasksPainted = ""; PaintTasks(); });
            if (one.Item1 != taskAgent) item.Icon = null;
            return (Control)item;
        })), "");
        var (page, content) = Column("Tarefas", filter, Press("Nova tarefa", TaskSheet, "solid"));
        taskList = content;
        tasksPainted = "";
        stage.Child = page;
        if (taskData is not null) PaintTasks();
        await ReadTasks();
        filter.Content = FilterWords();
    }
    Control FilterWords() => Across(6, Text(S(Rows(taskData, "agents").FirstOrDefault(one => S(one, "id") == taskAgent), "name") is { Length: > 0 } name ? name : "Todos os agentes", 13.5, "Muted"), Icon("chevron-down", 13));

    async Task ReadTasks()
    {
        taskData = await Ask("tasks");
        if (area == "tasks") PaintTasks();
    }

    void PaintTasks()
    {
        if (taskList is null) return;
        var state = archivedTasks + taskAgent + taskData?["tasks"]?.ToJsonString();
        if (state == tasksPainted) return;
        tasksPainted = state;
        taskList.Children.Clear();
        var tasks = Rows(taskData, "tasks").Where(one => taskAgent == "" || S(one, "agent") == taskAgent).ToList();
        foreach (var (key, name) in sections)
        {
            var here = tasks.Where(one => S(one, "section") == key).ToList();
            if (here.Count == 0) continue;
            if (key == "archived")
            {
                var show = Press((archivedTasks ? "Ocultar arquivadas" : "Mostrar arquivadas") + $" · {here.Count}", () => { archivedTasks = !archivedTasks; PaintTasks(); }, "");
                show.HorizontalAlignment = HorizontalAlignment.Left;
                taskList.Children.Add(show);
                if (!archivedTasks) continue;
            }
            else
            {
                var head = Text($"{name} · {here.Count}", 13, key == "needs_you" ? "Warn" : "Muted", strong: true);
                head.Margin = new Thickness(2, 12, 0, 0);
                taskList.Children.Add(head);
            }
            foreach (var task in here) taskList.Children.Add(TaskRow(task, key));
        }
        if (tasks.Count == 0)
        {
            var empty = Empty("tasks", "Nenhuma tarefa", taskAgent == "" ? "Peça algo a um agente e acompanhe por aqui." : "Este agente ainda não recebeu tarefas.");
            empty.Margin = new Thickness(0, 120, 0, 0);
            taskList.Children.Add(empty);
        }
    }

    Control TaskRow(JsonNode task, string section)
    {
        string title = S(task, "title"), preview = S(task, "preview").ReplaceLineEndings(" ");
        var face = Face(S(task, "agent"), 30);
        face.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(face, Dock.Left);
        var words = Down(2, Text(title, 14), Text(S(task, "name") + (preview != "" ? " · " + preview : ""), 12.5, "Muted"));
        var time = Text(When(S(task, "when")), 12, "Muted");
        time.Margin = new Thickness(12, 0, 6, 0);
        var right = new List<Control> { time };
        if (section is "done" or "needs_you" or "archived")
        {
            bool closed = section == "done";
            right.Add(IconButton(closed || section == "archived" ? "undo" : "check", closed || section == "archived" ? "Reabrir tarefa" : "Concluir tarefa", () => Run(async () =>
            {
                await Ask("task-status", new { project = S(task, "project"), chat = S(task, "chat"), closed = !closed && section != "archived" });
                await ReadTasks();
            })));
        }
        var row = RowButton(new DockPanel { Children = { face, words } }, title, () => OpenTalk(S(task, "agent"), S(task, "chat")));
        row.Padding = new Thickness(10, 8);
        var line = Line(row, [.. right]);
        return new Border { Child = line, BorderBrush = Tone("Edge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Background = Tone("Surface") };
    }

    internal void TaskSheet() => Run(async () =>
    {
        taskData ??= await Ask("tasks");
        var agents = Rows(taskData, "agents").ToList();
        if (agents.Count == 0) { Say("Crie um agente para dar a primeira tarefa."); return; }
        var chosen = agents.FirstOrDefault(one => S(one, "id") == taskAgent) ?? agents[0];
        string mode = S(chosen, "mode"), identity = Guid.NewGuid().ToString(), request = Guid.NewGuid().ToString();
        var text = Field("O que precisa ser feito?", "", many: true);
        text.Height = 130;
        text.VerticalContentAlignment = VerticalAlignment.Top;
        var permission = new Border();
        void Permission() => permission.Child = Select("Permissão", [("read-only", "Somente leitura"), ("write", "Pode alterar arquivos")], mode, value => mode = value);
        Permission();
        async Task Start()
        {
            if (string.IsNullOrWhiteSpace(text.Text)) { text.Focus(); return; }
            await Ask("start-task", new { workspace = S(chosen, "workspace"), agent = S(chosen, "id"), prompt = text.Text.Trim(), mode, chat = identity, request, files = Array.Empty<string>() });
            CloseSheet();
            Say("Tarefa enviada para " + S(chosen, "name") + ".");
            await ReadTasks();
        }
        var who = Select("Agente", [.. agents.Select(one => (S(one, "id"), S(one, "name")))], S(chosen, "id"), id => { chosen = agents.First(one => S(one, "id") == id); mode = S(chosen, "mode"); Permission(); });
        Sheet("Nova tarefa", Down(14, text, Across(8, who, permission)), Press("Cancelar", CloseSheet), Press("Enviar tarefa", () => Run(Start), "solid"));
        Dispatcher.UIThread.Post(() => text.Focus());
    });
}
