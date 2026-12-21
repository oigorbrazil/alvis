using System.Runtime.CompilerServices;
using Alvis.Mac;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Alvis.Mac.Checks;

/// <summary>The app without a screen, with the keyboard and the real service of fixture.py. Use: Checks address folder-for-the-pictures.</summary>
static class Checks
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().With(Program.Fonts).UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    static MainWindow window = null!;
    static string pictures = "";
    static int done;
    static string[] words = [];

    static async Task<int> Main(string[] arguments)
    {
        words = arguments;
        if (words[0] != "--icon") Directory.CreateDirectory(pictures = words[1]);
        using var session = HeadlessUnitTestSession.StartNew(typeof(Checks));
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        int code = 0;
        try { await session.Dispatch(async () => { if (words[0] == "--icon") Icon(words[1]); else if (words[0] == "--start") await Start(); else await All(words[0]); return 0; }, CancellationToken.None); Console.WriteLine($"{done} verificações concluídas."); }
        catch (Exception e) { Console.WriteLine(e); code = 1; }
        Environment.Exit(code);
        return code;
    }

    static void That(bool right, string message, [CallerLineNumber] int line = 0)
    {
        if (!right) { Picture("erro"); throw new Exception($"{message} (linha {line}; aviso na tela: “{window.Notice}”)"); }
        done++;
    }
    static async Task Until(Func<bool> ready, string message, [CallerLineNumber] int line = 0)
    {
        for (int i = 0; i < 300 && !ready(); i++) await Task.Delay(50);
        That(ready(), message, line);
    }
    static void Picture(string name)
    {
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
        window.CaptureRenderedFrame()?.Save(Path.Combine(pictures, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
    static IEnumerable<T> Everything<T>() where T : Control => window.GetVisualDescendants().OfType<T>().Where(one => one.IsEffectivelyVisible);
    static bool Shows(string text) => Everything<TextBlock>().Any(one => Words(one).Contains(text));
    static string Words(TextBlock block) => block.Inlines is { Count: > 0 } parts ? string.Concat(parts.OfType<Avalonia.Controls.Documents.Run>().Select(one => one.Text)) : block.Text ?? "";
    static Button Named(string name, [CallerLineNumber] int line = 0) => Everything<Button>().LastOrDefault(one => AutomationProperties.GetName(one) == name) ?? throw new Exception($"Não há o botão “{name}” (linha {line}).");
    static void Click(string name, [CallerLineNumber] int line = 0)
    {
        var button = Named(name, line);
        if (!button.IsEffectivelyEnabled) throw new Exception($"O botão “{name}” está desligado (linha {line}).");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static MenuItem Item(string text) => window.GetVisualDescendants().OfType<MenuItem>().First(one => one.Header?.ToString()?.Trim() == text);
    static async Task Pick(string text)
    {
        await Until(() => window.GetVisualDescendants().OfType<MenuItem>().Any(one => one.Header?.ToString()?.Trim() == text), $"O menu não mostrou “{text}”.");
        var item = Item(text);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Task.Delay(50);
    }
    static TextBox Field(string name) => Everything<TextBox>().Last(one => AutomationProperties.GetName(one) == name);
    static void Type(string name, string text) { var field = Field(name); field.Focus(); window.KeyTextInput(text); }

    /// <summary>The icon of the app in the format of Apple: one PNG for each size, with the margin that macOS expects.</summary>
    static void Icon(string file)
    {
        using var parts = new MemoryStream();
        foreach (var (kind, size) in new[] { ("ic11", 32), ("ic12", 64), ("ic07", 128), ("ic08", 256), ("ic13", 256), ("ic09", 512), ("ic14", 512), ("ic10", 1024) })
        {
            var view = new Border { Width = size, Height = size, Child = MainWindow.Mark(size * 824 / 1024d) };
            ((Border)view.Child).VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            view.Measure(new Size(size, size));
            view.Arrange(new Rect(0, 0, size, size));
            using var picture = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(size, size));
            picture.Render(view);
            using var png = new MemoryStream();
            picture.Save(png, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            parts.Write(System.Text.Encoding.ASCII.GetBytes(kind));
            parts.Write(Length(png.Length + 8));
            parts.Write(png.ToArray());
            done++;
        }
        File.WriteAllBytes(file, [.. "icns"u8, .. Length(parts.Length + 8), .. parts.ToArray()]);
        static byte[] Length(long value) { var bytes = BitConverter.GetBytes((uint)value); Array.Reverse(bytes); return bytes; }
    }

    /// <summary>The app starts the service by itself, as it does on a Mac, with nothing saved before.</summary>
    static async Task Start()
    {
        window = new MainWindow([]);
        window.Show();
        await Until(() => window.Ready && Shows("Crie seu primeiro agente"), "O serviço não abriu pelo aplicativo.");
        Picture("0-primeira-vez");
        window.Close();
    }

    static async Task All(string address)
    {
        window = new MainWindow(["--url", address]);
        window.Show();
        await Until(() => window.Ready && Shows("Escritor") && Shows("Revisor"), "Os agentes não apareceram.");
        That(window.Area == "agents", "O app abre em Agentes.");
        await Until(() => Shows("Resuma as vendas da semana") && Shows("Resposta de teste"), "A última conversa não abriu.");
        Picture("1-agentes");

        // Enter sends and Shift+Enter only breaks the line.
        window.Prompt!.Focus();
        window.KeyTextInput("Organize");
        window.KeyPress(Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, null);
        window.KeyTextInput("os pedidos");
        That(window.Prompt.Text!.ReplaceLineEndings("\n") == "Organize\nos pedidos", "Shift+Enter deve quebrar a linha.");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Until(() => window.Prompt?.Text is null or "" && Everything<SelectableTextBlock>().Any(one => one.Text?.Contains("os pedidos") == true), "A mensagem não foi enviada.");

        // A new conversation exists from its first message, and the one left keeps its draft.
        await Until(() => Everything<TextBlock>().Count(one => Words(one).Contains("Resposta de teste")) >= 2, "A resposta não chegou.");
        window.KeyTextInput("rascunho");
        var first = window.OpenChatId;
        Click("Nova conversa");
        That(window.OpenChatId == "" && window.Prompt!.Text == "", "A conversa nova deve começar vazia.");
        window.Prompt!.Focus();
        window.KeyTextInput("Faça um plano");
        Click("Enviar");
        await Until(() => window.OpenChatId != "" && Shows("Resposta de teste"), "A conversa nova não respondeu.");
        await window.Switch(first);
        That(window.Prompt!.Text == "rascunho", "O rascunho da conversa deve continuar nela.");
        window.Prompt.Text = "";
        Click("Conversas");
        await Until(() => window.GetVisualDescendants().OfType<MenuItem>().Count() >= 3, "O menu de conversas não abriu.");
        Picture("2-conversas");
        await Pick("Guia do frete");
        await Until(() => Shows("Escreva o guia do frete") || Everything<SelectableTextBlock>().Any(one => one.Text?.Contains("guia do frete") == true), "A conversa escolhida não abriu.");
        Picture("3-conversa");
        var link = Everything<SelectableTextBlock>().First(one => Words(one).Contains("precos.csv"));
        var place = link.TextLayout.HitTestTextPosition(Words(link).IndexOf("precos.csv") + 3);
        var point = link.TranslatePoint(place.Center, window)!.Value;
        window.MouseMove(point);
        That(ToolTip.GetTip(link)?.ToString()?.Contains("precos.csv") == true, "O link do texto não foi reconhecido no lugar dele.");

        // While the agent works a message guides it, and the button stops it when nothing is written.
        async Task Say(string text) { window.Prompt!.Focus(); window.KeyTextInput(text); await window.Send(false); }
        Click("Nova conversa");
        await Say(":guided: Ajuste o contexto");
        await Until(() => Everything<Button>().Any(one => AutomationProperties.GetName(one) == "Parar"), "O botão de parar não apareceu.");
        window.KeyTextInput("Olhe também o frete");
        await Until(() => Everything<Button>().Any(one => AutomationProperties.GetName(one) == "Orientar o agente"), "A orientação não foi oferecida.");
        That(Named("Pôr na fila").IsEffectivelyVisible, "Pôr na fila continua sendo uma escolha.");
        Click("Orientar o agente");
        await Until(() => window.Prompt!.Text is null or "" && Everything<SelectableTextBlock>().Any(one => one.Text == "Olhe também o frete"), "A orientação não entrou na conversa.");
        Picture("3-orientar");
        Click("Parar");
        await Until(() => Everything<Button>().All(one => AutomationProperties.GetName(one) != "Parar"), "O agente não parou.");

        // A question of the agent is answered in the conversation.
        Click("Nova conversa");
        await Say(":ask-native: Monte o cadastro");
        await Until(() => Shows("Qual banco usar?"), "A pergunta do agente não apareceu.");
        Picture("3-pergunta");
        Click("SQLite");
        Click("Responder");
        await Until(() => Shows("Escolha recebida: SQLite"), "A resposta não chegou ao agente.");
        Click("Conversas");
        await Pick("Guia do frete");
        await Until(() => Shows("precos.csv"), "A conversa não voltou.");

        // Putting a conversation away has a way back.
        var kept = window.OpenChatId;
        Click("Opções da conversa");
        await Pick("Mover para a Lixeira");
        await Until(() => window.Notice == "Conversa na Lixeira." && window.OpenChatId != kept, "A conversa não foi para a Lixeira.");
        Click("Desfazer");
        await Until(() => window.OpenChatId == kept, "Desfazer não trouxe a conversa de volta.");

        // A new agent.
        Click("Novo agente");
        await Task.Delay(50);
        Type("Nome do agente", "Planejador");
        Picture("4-novo-agente");
        Click("Criar agente");
        await Until(() => Shows("Planejador") && Shows("Nova conversa"), "O agente novo não abriu.");

        // Tasks.
        window.Go("tasks");
        await Until(() => Shows("Resuma as vendas da semana") && Shows("Concluídas"), "As tarefas não apareceram.");
        Click("Nova tarefa");
        await Until(() => Everything<TextBox>().Any(), "A folha da tarefa não abriu.");
        Type("O que precisa ser feito?", "Liste os fretes atrasados");
        Click("Enviar tarefa");
        await Until(() => Shows("Liste os fretes atrasados"), "A tarefa não entrou na lista.");
        await Task.Delay(1500);
        Picture("5-tarefas");

        // Notes: saved while one writes, and kept when one leaves.
        window.Go("notes");
        await Until(() => Shows("Reunião"), "As anotações não apareceram.");
        Click("Reunião");
        await Until(() => Everything<TextBox>().Any(one => one.Text?.Contains("Fechar o frete") == true), "A anotação não abriu.");
        Picture("6-anotacoes");
        Click("Ler");
        await Until(() => Shows("☐") && Shows("☑"), "A leitura não mostrou a lista.");
        Click("Editar");

        // A note changed by another program is never written over.
        var file = Directory.GetFiles(words[2], "reuniao*.md", SearchOption.AllDirectories).Single();
        var other = File.ReadAllText(file).Replace("Fechar o frete", "Fechar o contrato");
        File.WriteAllText(file, other);
        Type("Escreva em Markdown", "Meu texto ");
        await Until(() => Shows("Esta anotação mudou em outro lugar"), "O conflito não foi mostrado.");
        That(File.ReadAllText(file) == other, "A versão do arquivo não pode ser perdida.");
        Picture("6-conflito");
        Click("Salvar uma cópia");
        await Until(() => Shows("Reunião (cópia)") && !window.NoteChanged, "A cópia não foi salva.");
        That(File.ReadAllText(file) == other, "A cópia não pode mudar a nota original.");
        Click("Nova anotação");
        await Until(() => window.OpenNoteId != "" && Field("Título").Text == "", "A anotação nova não abriu.");
        Type("Título", "Compras");
        Type("Escreva em Markdown", "Papel e tinta");
        That(window.NoteChanged, "O texto novo deve ficar marcado para salvar.");
        window.Go("library");
        await Until(() => window.Area == "library" && !window.NoteChanged, "A anotação deve ser salva ao sair.");

        // Library: the folders belong to the agents, and an unknown file is never run.
        await Until(() => Shows("precos.csv") && Shows("Entregas"), "A Biblioteca não mostrou os arquivos.");
        That(!Shows("Pastas para todos"), "As pastas são sempre de um agente.");
        Picture("7-biblioteca");
        Click("Entregas");
        await Until(() => Shows("guia-do-frete.md") && !Shows("precos.csv"), "A pasta deve mostrar só o que está nela.");
        Click("Pastas dos projetos");
        await Until(() => Everything<Button>().Any(one => AutomationProperties.GetName(one) == "Loja"), "As pastas dos projetos não apareceram.");
        That(MainWindow.Opening("/a/relatorio.pdf") is ["/a/relatorio.pdf"] && MainWindow.Opening("/a/instalar.command")[0] == "-R" && MainWindow.Opening("/a/rodar.sh")[0] == "-t" && MainWindow.Opening("/a/sem-nome")[0] == "-R", "Nada que um agente fez deve ser executado.");

        window.Go("notes");
        await Until(() => Shows("Compras"), "A anotação salva ao sair não está na lista.");

        bool signed=false, pending=false;
        var sent="";
        window.TestAccount = request =>
        {
            var data=System.Text.Json.JsonSerializer.SerializeToNode(request)!;
            var action=data["action"]!.ToString();
            if (action=="email") pending=true;
            if (action=="code") { pending=false; signed=true; }
            if (action=="leave") signed=false;
            return Task.FromResult(System.Text.Json.JsonSerializer.SerializeToNode(new {
                signedIn=signed, user=signed?new { id="a",email="mac@example.invalid" }:null,
                login=pending?new {state="pending",email="mac@example.invalid"}:null })!);
        };
        window.Relay = async (request, token, progress) =>
        {
            var data=System.Text.Json.JsonSerializer.SerializeToNode(request)!;
            var spec=data["spec"];
            if (spec?["op"]?.ToString()=="run")
            {
                sent=spec["provider"]+"-"+spec["access"];
                if (spec["prompt"]?.ToString()=="parar") await Task.Delay(10000,token);
            }
            return System.Text.Json.JsonSerializer.SerializeToNode(new {
                computers=new[]{new { name="PC do escritório",id="b",peer="other",online=true }},
                agents=new[]{new {key="atlas",name="Atlas",provider="codex"}},
                name="Atlas",text="Resposta do Windows" })!;
        };
        Click("Dispositivos");
        await Until(()=>Shows("Conectar ao Windows"),"Entrada da conta");
        Type("E-mail da conta Alvis","mac@example.invalid");
        Click("Enviar link de acesso");
        await Until(()=>Shows("Confirmar código"),"Código da conta");
        Type("Código do e-mail","123456");
        Click("Confirmar código");
        await Until(()=>Shows("PC do escritório"),"Descoberta do Windows");
        Picture("12-dispositivos");
        Click("Ver agentes");
        await Until(()=>Shows("Atlas"),"Lista remota");
        Click("Novo agente");
        await Until(()=>Shows("Criar no Windows"),"Criar no computador");
        Type("Nome do agente","Atlas");
        Click("Criar no Windows");
        await Until(()=>Shows("Resposta do Windows"),"Histórico remoto");
        Click("Provedor remoto"); await Pick("Claude");
        Click("Permissões"); await Pick("Pedir aprovação");
        Type("Mensagem para Atlas","teste");
        Click("Enviar");
        That(sent=="claude-ask","Provedor e permissão por pedido");
        Picture("13-agente-remoto");
        Type("Mensagem para Atlas","parar");
        Click("Enviar"); Click("Parar");
        await Until(()=>Shows("Parada solicitada"),"Parar agente");
        Click("Agentes");
        await Until(()=>Shows("Conversar"),"Voltar aos agentes remotos");
        Click("Conversar");
        await Until(()=>Shows("Somente leitura"),"A conversa reabre sem elevar acesso");
        window.Go("devices");
        await Until(()=>Shows("Sair da conta"),"Conta conectada");
        Click("Sair da conta");
        await Until(()=>Shows("Conectar ao Windows"),"Sair da conta");

        // Settings, in the two themes.
        window.Go("settings");
        await Until(() => Shows("Alvis para macOS") && Shows("Verificar de novo"), "As configurações não abriram.");
        Picture("8-configuracoes");
        Click("Tema");
        await Pick("Escuro");
        await Until(() => Shows("Alvis para macOS") && Application.Current!.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark, "O tema escuro não entrou.");
        Picture("9-configuracoes-escuro");
        window.Go("agents");
        await Until(() => Shows("Escritor"), "Os agentes não voltaram.");
        Click("Escritor");
        await Until(() => Shows("Resposta de teste"), "A conversa não abriu no tema escuro.");
        Picture("10-agentes-escuro");
        window.Width = 820; window.Height = 560;
        await Task.Delay(100);
        Picture("11-janela-pequena");
        window.Close();
    }
}
