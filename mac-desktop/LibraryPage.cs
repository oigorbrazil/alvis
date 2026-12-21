using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

// The files that the agents made and received. A folder belongs to one agent.
public partial class MainWindow
{
    JsonNode? library;                       // the answer of "files"
    StackPanel? shelves, files;
    string libraryPlace = "all", libraryWord = "", libraryPath = "";   // "all", "code", "favorites", "agent:id", "folder:id" or "browse:root"
    int filesShown;

    IEnumerable<JsonNode> Folders => Rows(library, "folders");
    JsonNode? Folder(string id) => Folders.FirstOrDefault(one => S(one, "id") == id);

    async Task LibraryPage()
    {
        shelves = new StackPanel { Spacing = 2 };
        files = new StackPanel { Spacing = 2, MaxWidth = 900, Margin = new Thickness(24, 18) };
        filesShown = 100;
        var search = Field("Buscar arquivos", libraryWord);
        search.TextChanged += (_, _) => { libraryWord = search.Text ?? ""; filesShown = 100; PaintFiles(); };
        search.Margin = new Thickness(12, 12, 12, 8);
        stage.Child = Beside(search, shelves, new ScrollViewer { Content = files, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }, 256);
        if (library is not null) PaintLibrary();
        await ReadLibrary(await Ask("files"));
        // The service reads the folders a little at a time: the page follows it until the end.
        for (int i = 0; i < 40 && True(library, "reading") && area == "library"; i++)
        {
            await Task.Delay(1500);
            if (area == "library") await ReadLibrary(await Ask("files"));
        }
    }

    Task ReadLibrary(JsonNode data)
    {
        library = data;
        if (libraryPlace.StartsWith("folder:") && Folder(libraryPlace[7..]) is null) libraryPlace = "all";
        if (libraryPlace.StartsWith("agent:") && Rows(library, "agents").All(one => S(one, "id") != libraryPlace[6..])) libraryPlace = "all";
        if (area == "library") PaintLibrary();
        return Task.CompletedTask;
    }
    async Task Library(string operation, object data)
    {
        var body = System.Text.Json.JsonSerializer.SerializeToNode(data)!.AsObject();
        body["operation"] = operation;
        await ReadLibrary(await Ask("file", body));
    }

    void EnterShelf(string place)
    {
        (libraryPlace, libraryPath, filesShown) = (place, "", 100);
        PaintLibrary();
    }

    void PaintLibrary()
    {
        if (shelves is null) return;
        shelves.Children.Clear();
        void Shelf(string place, Control mark, string name, int depth = 0, JsonNode? folder = null)
        {
            mark.Margin = new Thickness(depth * 16, 0, 9, 0);
            DockPanel.SetDock(mark, Dock.Left);
            var button = RowButton(new DockPanel { Children = { mark, Text(name, 13.5) } }, name, () => EnterShelf(place), place == libraryPlace);
            if (folder is not null) button.ContextFlyout = ShelfMenu(folder);
            shelves.Children.Add(button);
        }
        Shelf("all", Icon("library", 16), "Todos os arquivos");
        Shelf("favorites", Icon("star", 16), "Favoritos");
        if (Rows(library, "files").Any(one => True(one, "code"))) Shelf("code", Icon("terminal", 16), "Código");
        Shelf("browse:", Icon("folder", 16), "Pastas dos projetos");
        foreach (var owner in Rows(library, "agents"))
        {
            var id = S(owner, "id");
            if (Rows(library, "files").All(one => S(one, "agent") != id) && Folders.All(one => S(one, "agent") != id)) continue;
            Shelf("agent:" + id, Face(id, 20), S(owner, "name"));
            void Inside(string parent, int depth)
            {
                foreach (var folder in Folders.Where(one => S(one, "agent") == id && S(one, "parent") == parent).OrderBy(one => S(one, "name"), StringComparer.CurrentCultureIgnoreCase))
                {
                    Shelf("folder:" + S(folder, "id"), Icon("folder", 15), S(folder, "name"), depth, folder);
                    if (depth < 5) Inside(S(folder, "id"), depth + 1);
                }
            }
            Inside("", 1);
        }
        PaintFiles();
    }

    MenuFlyout ShelfMenu(JsonNode folder)
    {
        var id = S(folder, "id");
        var menu = new MenuFlyout();
        menu.Items.Add(Choice("Nova pasta aqui", "folder-plus", () => NewShelf(S(folder, "agent"), id)));
        menu.Items.Add(Choice("Renomear", "pencil", () => AskName("Renomear pasta", "Nome da pasta", S(folder, "name"), "Salvar", name => Library("rename", new { id, name }))));
        menu.Items.Add(Choice("Remover pasta", "trash", () => Run(async () =>
        {
            await Library("remove-folder", new { id });
            Say("Pasta removida. Os arquivos continuam na Biblioteca.", "Desfazer", () => Run(() => Library("restore-folder", new { id })));
        })));
        return menu;
    }

    void NewShelf(string owner, string parent) => AskName("Nova pasta", "Nome da pasta", "", "Criar", async name =>
    {
        var id = Guid.NewGuid().ToString("N");
        await Library("folder", new { id, name, agent = owner, parent });
        EnterShelf("folder:" + id);
    });

    void PaintFiles()
    {
        if (files is null) return;
        if (libraryPlace.StartsWith("browse:")) { Run(BrowsePage); return; }
        files.Children.Clear();
        string word = libraryWord.Trim(), owner = "", folder = "";
        if (libraryPlace.StartsWith("agent:")) owner = libraryPlace[6..];
        if (libraryPlace.StartsWith("folder:")) { folder = libraryPlace[7..]; owner = S(Folder(folder), "agent"); }
        var title = libraryPlace switch { "all" => "Todos os arquivos", "favorites" => "Favoritos", "code" => "Código", _ => folder != "" ? S(Folder(folder), "name") : S(Rows(library, "agents").FirstOrDefault(one => S(one, "id") == owner), "name") };
        var tools = new List<Control>();
        if (owner != "") tools.Add(Press("Nova pasta", () => NewShelf(owner, folder), "line"));
        var head = Line(Text(title, 22, strong: true), [.. tools]);
        head.Margin = new Thickness(0, 0, 0, 12);
        files.Children.Add(head);
        if (owner != "" && word == "")
            foreach (var inside in Folders.Where(one => S(one, "agent") == owner && S(one, "parent") == folder).OrderBy(one => S(one, "name"), StringComparer.CurrentCultureIgnoreCase))
            {
                var card = FileRow("folder", S(inside, "name"), "Pasta", "", () => EnterShelf("folder:" + S(inside, "id")));
                card.ContextFlyout = ShelfMenu(inside);
                files.Children.Add(card);
            }
        var found = Rows(library, "files").Where(one => libraryPlace switch
        {
            "favorites" => True(one, "favorite"), "code" => True(one, "code"), "all" => !True(one, "code"),
            _ => S(one, "agent") == owner && S(one, "folder") == folder && !True(one, "code")
        } && Found(S(one, "name") + " " + S(one, "chat_title"), word)).OrderByDescending(one => At(one, "modified", 1000)).ToList();
        foreach (var file in found.Take(filesShown))
        {
            var detail = string.Join(" · ", new[] { S(file, "agent_name"), S(file, "chat_title"), Size(S(file, "size")) }.Where(part => part != ""));
            Button more = null!;
            more = IconButton("more", "Opções de " + S(file, "name"), () => Drop(more, FileChoices(file), PlacementMode.BottomEdgeAlignedRight));
            var row = FileRow(S(file, "kind"), S(file, "name"), detail, When(At(file, "modified", 1000)), () => OpenFile(S(file, "path")), True(file, "favorite"));
            files.Children.Add(Line(row, more));
        }
        if (found.Count > filesShown)
        {
            var next = Press($"Mostrar mais {Math.Min(100, found.Count - filesShown)}", () => { filesShown += 100; PaintFiles(); });
            next.HorizontalAlignment = HorizontalAlignment.Center;
            next.Margin = new Thickness(0, 10, 0, 0);
            files.Children.Add(next);
        }
        if (files.Children.Count == 1)
        {
            var empty = word != "" ? Empty("search", "Nada encontrado", "Tente outro nome.") : libraryPlace == "favorites" ? Empty("star", "Nenhum favorito", "Marque um arquivo pelo menu dele.") : Empty("library", "Nenhum arquivo aqui", "O que os agentes criarem aparece na Biblioteca.");
            empty.Margin = new Thickness(0, 100, 0, 0);
            files.Children.Add(empty);
        }
    }

    static Button FileRow(string kind, string name, string detail, string when, Action open, bool favorite = false)
    {
        var mark = Icon(kind switch { "folder" => "folder", "image" => "image", "sheet" => "table", "code" => "terminal", "media" => "play", _ => "file" }, 19);
        mark.Margin = new Thickness(2, 0, 12, 0);
        DockPanel.SetDock(mark, Dock.Left);
        var time = Text(when, 12, "Muted");
        time.Margin = new Thickness(12, 0, 4, 0);
        var title = Across(6, Text(name, 14));
        if (favorite) title.Children.Add(Icon("star", 13));
        var row = RowButton(new DockPanel { Children = { mark, Line(Down(1, title, Text(detail, 12.5, "Muted")), time) } }, name, open);
        row.Padding = new Thickness(10, 8);
        return row;
    }

    static string Size(string bytes) => !double.TryParse(bytes, NumberStyles.Float, CultureInfo.InvariantCulture, out var size) ? ""
        : size < 1000 ? $"{size} B" : size < 1e6 ? $"{size / 1e3:0} KB" : size < 1e9 ? $"{size / 1e6:0.0} MB" : $"{size / 1e9:0.0} GB";

    IEnumerable<Control> FileChoices(JsonNode file)
    {
        string id = S(file, "id"), path = S(file, "path"), owner = S(file, "agent");
        bool favorite = True(file, "favorite");
        yield return Choice("Abrir", "file", () => OpenFile(path));
        yield return Choice("Mostrar no Finder", "folder", () => Reveal(path));
        if (S(file, "chat") != "") yield return Choice("Abrir conversa", "chat", () => OpenTalk(owner, S(file, "chat")));
        yield return new Separator();
        var move = new MenuItem { Header = "Mover para", Icon = Icon("folder", 15) };
        var places = Folders.Where(one => S(one, "agent") == owner).OrderBy(one => S(one, "name"), StringComparer.CurrentCultureIgnoreCase).Select(one => (S(one, "id"), S(one, "name"))).Prepend(("", "Sem pasta")).ToList();
        foreach (var (folder, name) in places)
        {
            var item = Choice(name, "check", () => Run(() => Library("move", new { ids = new[] { id }, folder })));
            if (S(file, "folder") != folder) item.Icon = null;
            move.Items.Add(item);
        }
        if (places.Count > 1) yield return move;
        yield return Choice(favorite ? "Tirar dos favoritos" : "Favoritar", "star", () => Run(() => Library("favorite", new { ids = new[] { id }, on = !favorite })));
        yield return Choice("Tirar da Biblioteca", "close", () => Run(async () =>
        {
            await Library("hide", new { ids = new[] { id }, on = true });
            Say("O arquivo saiu da Biblioteca e continua no lugar dele.", "Desfazer", () => Run(() => Library("hide", new { ids = new[] { id }, on = false })));
        }));
    }

    // --- The folders of the projects, for reading ---

    async Task BrowsePage()
    {
        var (place, path) = (libraryPlace, libraryPath);
        var data = await Ask("file", new { operation = "browse", root = place[7..], path });
        if (files is null || area != "library" || libraryPlace != place || libraryPath != path) return;
        files.Children.Clear();
        var trail = new WrapPanel { Margin = new Thickness(-8, 0, 0, 12) };
        void Step(string name, Action go, bool last)
        {
            if (trail.Children.Count > 0) trail.Children.Add(Icon("chevron", 13));
            trail.Children.Add(Press(Text(name, 15, last ? "Ink" : "Muted", strong: last), name, go));
        }
        void Enter(string root, string inside) { (libraryPlace, libraryPath) = ("browse:" + root, inside); PaintFiles(); }
        var rootId = S(data, "root");
        var parts = S(data, "path").Split('/', StringSplitOptions.RemoveEmptyEntries);
        var names = Rows(data, "trail").Select(one => one.ToString()).ToList();
        Step("Pastas dos projetos", () => EnterShelf("browse:"), rootId == "");
        if (rootId != "") Step(S(data, "name"), () => Enter(rootId, ""), parts.Length == 0);
        for (int i = 0; i < parts.Length; i++)
        {
            var inside = string.Join('/', parts.Take(i + 1));
            Step(i < names.Count ? names[i] : parts[i], () => Enter(rootId, inside), i == parts.Length - 1);
        }
        files.Children.Add(trail);
        foreach (var entry in Rows(data, "entries").Where(one => Found(S(one, "name"), libraryWord.Trim())))
        {
            bool folder = True(entry, "folder");
            files.Children.Add(FileRow(folder ? "folder" : S(entry, "kind"), S(entry, "name"), folder ? "Pasta" : Size(S(entry, "size")), When(At(entry, "modified", 1000)),
                folder ? () => Enter(S(entry, "root"), S(entry, "path")) : () => OpenFile(S(entry, "full"))));
        }
        if (files.Children.Count == 1) files.Children.Add(Empty("folder", "Nada aqui", "Esta pasta não tem arquivos para mostrar."));
        if (True(data, "truncated")) files.Children.Add(Text("Há mais itens nesta pasta. Abra no Finder para ver todos.", 12.5, "Muted"));
    }
}
