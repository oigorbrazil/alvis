using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

// The personal notebook. Each note is a Markdown file in the Second Brain of this Mac, saved while one writes.
public partial class MainWindow
{
    readonly DispatcherTimer noteClock = new() { Interval = TimeSpan.FromMilliseconds(900) };
    readonly SemaphoreSlim noteTurn = new(1, 1);      // one save at a time
    JsonNode? notebook;                               // the last answer of "list"
    JsonObject? note;                                 // the open one, as it is in the file; without "revision" while it is new
    StackPanel? noteList;
    Border? noteStage;
    TextBlock? noteState;
    Button? noteFolder;
    string noteTitle = "", noteText = "", noteWord = "", noteShelf = "*";   // "*" is every folder
    bool archivedNotes, reading;
    int notePage;

    internal bool NoteChanged => note is not null && (noteTitle.Trim() != S(note, "title") || noteText != S(note, "text")) && (note["revision"] is not null || (noteTitle + noteText).Trim() != "");
    internal string OpenNoteId => S(note, "id");
    JsonObject NoteFolders => notebook?["folders"] as JsonObject ?? [];
    async Task<bool> LeaveNotes() => area != "notes" || await SaveNote();

    async Task NotesPage()
    {
        noteClock.Tick -= SaveSoon;
        noteClock.Tick += SaveSoon;
        noteList = new StackPanel { Spacing = 2 };
        noteStage = new Border();
        var search = Field("Buscar anotações", noteWord);
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        wait.Tick += (_, _) => { wait.Stop(); notePage = 0; Run(ReadNotes); };
        search.TextChanged += (_, _) => { noteWord = search.Text ?? ""; wait.Stop(); wait.Start(); };
        var add = IconButton("plus", "Nova anotação", () => Run(NewNote), 34);
        add.Margin = new Thickness(6, 0, 0, 0);
        noteFolder = Press(Text("Todas as anotações", 13.5), "Pasta das anotações", () => FolderMenu(noteFolder!));
        noteFolder.HorizontalAlignment = HorizontalAlignment.Left;
        noteFolder.Margin = new Thickness(-6, 0, 0, 0);
        var head = Down(6, Line(search, add), noteFolder);
        head.Margin = new Thickness(12, 12, 12, 6);
        stage.Child = Beside(head, noteList, noteStage, 292);
        PaintNote();
        await ReadNotes();
    }

    async Task ReadNotes()
    {
        JsonObject Request() => new() { ["op"] = "list", ["query"] = noteWord.Trim(), ["page"] = notePage, ["archived"] = archivedNotes, ["catalog"] = true };
        try
        {
            var body = Request();
            if (noteShelf != "*") body["folder"] = noteShelf;
            notebook = await Ask("notebook", body);
        }
        catch (IOException e) when (e.Message.Contains("Second Brain"))
        {
            if (area != "notes" || noteList is null || noteStage is null) return;
            noteList.Children.Clear();
            var make = Press("Criar pasta de notas", () => Run(async () =>
            {
                Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "second brain"));
                await NotesPage();
            }), "solid");
            make.HorizontalAlignment = HorizontalAlignment.Center;
            var first = Down(0, Empty("book", "Escolha onde guardar", "As anotações são arquivos Markdown na pasta “second brain”, em Documentos."), make);
            first.VerticalAlignment = VerticalAlignment.Center;
            noteStage.Child = first;
            return;
        }
        if (area == "notes") PaintNotes();
    }

    string ShelfName(string id) => id == "*" ? archivedNotes ? "Arquivadas" : "Todas as anotações" : id == "" ? "Sem pasta" : S(NoteFolders[id], "name");

    void PaintNotes()
    {
        if (noteList is null || noteFolder is null) return;
        noteFolder.Content = Across(6, Icon("folder", 15), Text(ShelfName(noteShelf), 13.5), Icon("chevron-down", 12));
        noteList.Children.Clear();
        foreach (var row in Rows(notebook, "entries"))
        {
            var id = S(row, "id");
            var time = Text(When(At(row, "modified")), 12, "Muted");
            time.Margin = new Thickness(8, 0, 0, 0);
            var title = Text(S(row, "title"), 14, strong: true);
            var right = new List<Control>();
            if (True(row, "pinned")) right.Add(Icon("pin", 12));
            right.Add(time);
            var button = RowButton(Down(2, Line(title, [.. right]), Text(S(row, "preview") is { Length: > 0 } said ? said : "Sem texto", 12.5, "Muted")), S(row, "title"), () => Run(() => OpenNote(id)), id == OpenNoteId);
            button.Padding = new Thickness(10, 8);
            noteList.Children.Add(button);
        }
        int total = int.TryParse(S(notebook, "total"), out var count) ? count : 0, pages = (total + 29) / 30;
        if (pages > 1)
            noteList.Children.Add(Line(Text($"Página {notePage + 1} de {pages}", 12.5, "Muted"), PageButton("chevron-left", "Página anterior", -1, notePage > 0), PageButton("chevron", "Próxima página", 1, notePage + 1 < pages)));
        if (total == 0) noteList.Children.Add(Empty("book", noteWord.Trim() != "" ? "Nada encontrado" : "Nenhuma anotação", noteWord.Trim() != "" ? "Tente outras palavras." : "Escreva a primeira pelo botão +."));
    }
    Button PageButton(string icon, string name, int way, bool on)
    {
        var button = IconButton(icon, name, () => { notePage += way; Run(ReadNotes); });
        button.IsEnabled = on;
        return button;
    }

    void FolderMenu(Control from)
    {
        var items = new List<Control>();
        void Enter(string shelf, bool archived) { noteShelf = shelf; archivedNotes = archived; notePage = 0; Run(ReadNotes); }
        Control Mark(string text, string icon, bool on, Action action) => Choice(text, on ? "check" : icon, action);
        items.Add(Mark("Todas as anotações", "book", noteShelf == "*" && !archivedNotes, () => Enter("*", false)));
        foreach (var (id, depth) in Branches()) items.Add(Mark(new string(' ', depth * 4) + S(NoteFolders[id], "name"), "folder", noteShelf == id, () => Enter(id, false)));
        if (True(notebook, "hasArchived")) items.Add(Mark("Arquivadas", "archive", archivedNotes, () => Enter("*", true)));
        items.Add(new Separator());
        items.Add(Choice("Nova pasta", "folder-plus", () => AskName("Nova pasta", "Nome da pasta", "", "Criar", async name =>
        {
            var made = S(await Ask("notebook", new { op = "create-folder", name, parent = NoteFolders.ContainsKey(noteShelf) ? noteShelf : "" }), "id");
            Enter(made, false);
        })));
        if (NoteFolders.ContainsKey(noteShelf))
        {
            var folder = noteShelf;
            items.Add(Choice("Renomear pasta", "pencil", () => AskName("Renomear pasta", "Nome da pasta", S(NoteFolders[folder], "name"), "Salvar", async name => { await Ask("notebook", new { op = "rename-folder", folder, name }); await ReadNotes(); })));
            items.Add(Choice("Excluir pasta vazia", "trash", () => Run(async () => { await Ask("notebook", new { op = "remove-folder", folder }); Enter("*", false); })));
        }
        Drop(from, items);
    }
    /// <summary>The folders in the order of a tree, with the depth of each one.</summary>
    IEnumerable<(string Id, int Depth)> Branches(string parent = "", int depth = 0)
    {
        foreach (var (id, _) in NoteFolders.Where(one => S(one.Value, "parent") == parent).OrderBy(one => S(one.Value, "name"), StringComparer.CurrentCultureIgnoreCase).ToList())
        {
            yield return (id, depth);
            foreach (var inside in Branches(id, depth + 1)) yield return inside;
        }
    }

    // --- The open note ---

    internal async Task OpenNote(string id)
    {
        if (id == OpenNoteId || !await SaveNote()) return;
        Take(await Ask("notebook", new { op = "read", id }));
        reading = false;
        PaintNote();
        PaintNotes();
    }

    void Take(JsonNode saved)
    {
        note = saved.DeepClone().AsObject();
        (noteTitle, noteText) = (S(note, "title"), S(note, "text"));
    }

    internal async Task NewNote()
    {
        if (!await SaveNote()) return;
        note = new JsonObject { ["id"] = Guid.NewGuid().ToString("N") + ".md", ["title"] = "", ["text"] = "", ["pinned"] = false, ["archived"] = false, ["folder"] = NoteFolders.ContainsKey(noteShelf) ? noteShelf : "" };
        (noteTitle, noteText, reading) = ("", "", false);
        PaintNote();
        PaintNotes();
    }

    void PaintNote()
    {
        if (noteStage is null) return;
        if (note is null) { noteStage.Child = Empty("book", "Suas anotações", "Escolha uma anotação ou crie outra."); return; }
        var title = new TextBox { Text = noteTitle, PlaceholderText = "Título", FontSize = 22, FontWeight = FontWeight.SemiBold, MaxLength = 180 };
        var text = new TextBox { Text = noteText, PlaceholderText = "Escreva em Markdown", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 14.5, LineHeight = 23, MaxLength = 40000, VerticalContentAlignment = VerticalAlignment.Top };
        foreach (var field in new[] { title, text })
        {
            field.BorderThickness = new Thickness(0);
            field.Background = Brushes.Transparent;
            field.Padding = new Thickness(0, 4);
            field.Resources["TextControlBackgroundFocused"] = field.Resources["TextControlBackgroundPointerOver"] = Brushes.Transparent;
            field.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
            AutomationProperties.SetName(field, field.PlaceholderText!);
        }
        title.TextChanged += (_, _) => { noteTitle = title.Text ?? ""; Written(); };
        text.TextChanged += (_, _) => { noteText = text.Text ?? ""; Written(); };
        noteState = Text("", 12.5, "Muted");
        NoteStatus();
        Button more = null!;
        more = IconButton("more", "Opções da anotação", () => NoteMenu(more));
        var look = Press(reading ? "Editar" : "Ler", () => { reading = !reading; PaintNote(); }, "");
        var head = Line(noteState, look, more);
        head.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(title, Dock.Top);
        Control body = reading ? new ScrollViewer { Content = Markdown.Render(noteText, OpenLink), Margin = new Thickness(0, 8, 0, 0) } : text;
        noteStage.Child = new DockPanel { MaxWidth = 760, Margin = new Thickness(32, 14, 32, 16), Children = { head, title, body } };
        if (noteTitle == "" && noteText == "") Dispatcher.UIThread.Post(() => title.Focus());
    }

    void Written()
    {
        NoteStatus();
        noteClock.Stop();
        if (NoteChanged) noteClock.Start();
    }
    void NoteStatus() { if (noteState is not null) noteState.Text = NoteChanged ? "Salvando…" : note?["revision"] is null ? "Nova anotação" : "Salva"; }
    void SaveSoon(object? sender, EventArgs e) { noteClock.Stop(); Run(async () => { if (await SaveNote() && area == "notes") await ReadNotes(); }); }

    JsonObject NoteBody(string op) => new()
    {
        ["op"] = op, ["id"] = OpenNoteId, ["title"] = noteTitle.Trim(), ["text"] = noteText, ["pinned"] = True(note, "pinned"), ["archived"] = True(note, "archived"), ["folder"] = S(note, "folder")
    };

    /// <summary>False when what is written could not be kept: the page stays open, with the text in it.</summary>
    internal async Task<bool> SaveNote(bool always = false)
    {
        noteClock.Stop();
        await noteTurn.WaitAsync();
        try
        {
            if (note is null || !NoteChanged && !always) return true;
            bool first = note["revision"] is null;
            var body = NoteBody(first ? "record" : "update");
            if (!first) body["revision"] = S(note, "revision");
            string title = noteTitle, text = noteText;
            var saved = (await Ask("notebook", body)).DeepClone().AsObject();
            note = saved;
            // The service gives a name to a note without a title. What was typed while it saved stays.
            if (noteTitle == title && title.Trim() == "") noteTitle = S(saved, "title");
            if (noteText == text) noteText = S(saved, "text");
            NoteStatus();
            if (NoteChanged) noteClock.Start();
            return true;
        }
        catch (IOException e) when (e.Message.Contains("mudou"))
        {
            NoteConflict();
            return false;
        }
        finally { noteTurn.Release(); }
    }

    /// <summary>The file changed in another program. Nothing is written over it without the person choosing.</summary>
    void NoteConflict() => Sheet("Esta anotação mudou em outro lugar", Text("Guarde o que você escreveu em uma cópia ou abra a versão que está no arquivo.", 14, "Muted", wrap: true),
        Press("Abrir a do arquivo", () => Run(async () => { var id = OpenNoteId; CloseSheet(); Take(await Ask("notebook", new { op = "read", id })); PaintNote(); await ReadNotes(); })),
        Press("Salvar uma cópia", () => Run(async () =>
        {
            CloseSheet();
            note = new JsonObject { ["id"] = Guid.NewGuid().ToString("N") + ".md", ["title"] = "", ["text"] = "", ["pinned"] = false, ["archived"] = false, ["folder"] = S(note, "folder") };
            noteTitle = (noteTitle.Trim() + " (cópia)").Trim();
            if (await SaveNote()) { PaintNote(); await ReadNotes(); }
        }), "solid"));

    void NoteMenu(Control from)
    {
        if (note is null) return;
        async Task Set(string key, JsonNode value)
        {
            if (!await SaveNote() || note?["revision"] is null) return;
            var before = note[key]?.DeepClone();
            note[key] = value;
            try { await SaveNote(true); } catch { if (note is not null) note[key] = before; throw; }
            await ReadNotes();
        }
        bool pinned = True(note, "pinned"), archived = True(note, "archived");
        var move = new MenuItem { Header = "Mover para", Icon = Icon("folder", 15) };
        foreach (var (id, name) in Branches().Select(one => (one.Id, S(NoteFolders[one.Id], "name"))).Prepend(("", "Sem pasta")))
        {
            var item = Choice(name, "check", () => Run(() => Set("folder", id)));
            if (S(note, "folder") != id) item.Icon = null;
            move.Items.Add(item);
        }
        Drop(from, [
            Choice(pinned ? "Desafixar" : "Fixar no topo", "pin", () => Run(() => Set("pinned", !pinned))), move,
            Choice(archived ? "Tirar do arquivo" : "Arquivar", "archive", () => Run(async () => { await Set("archived", !archived); note = null; PaintNote(); Say(archived ? "A anotação voltou." : "Anotação arquivada."); })),
            Choice("Copiar texto", "copy", () => Run(() => Copy(noteText)))], PlacementMode.BottomEdgeAlignedRight);
    }
}
