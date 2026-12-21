using System.IO;
using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // Plain squares stand for the pictures, which are not part of the project. --emoji-file shows the real ones in the screenshot.
 async Task ExerciseEmoji()
 {
  static void Check(bool good,string message){if(!good)throw new IOException("Emojis: "+message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  static int Signs(DependencyObject at)=>Descendants<Emoji.Sign>(at).Count();
  var folder=Directory.CreateTempSubdirectory("alvis-emoji-").FullName;var file=Path.Combine(folder,"emoji.zip");var kept=page.Content;
  try{
   using(var zip=ZipFile.Open(file,ZipArchiveMode.Create))foreach(var name in new[]{"1f600","2764-fe0f","2600-fe0f","1f44d-1f3fd","1f468-200d-1f4bb","1f441-fe0f-200d-1f5e8-fe0f","1f1e7-1f1f7","0031-fe0f-20e3"}){
    var square=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{60,170,250,255},4);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(square));
    var bytes=new MemoryStream();png.Save(bytes);using var to=zip.CreateEntry(name+".png").Open();bytes.WriteTo(to);
   }
   Check(!Emoji.In("Oi 😀"),"sem as figuras, o texto mudou.");
   Emoji.Reload(file);
   foreach(var one in new[]{"😀","❤️","👍🏽","👨‍💻","👁️‍🗨️","👁‍🗨","🇧🇷","1️⃣"})Check(Emoji.In("a "+one),"não reconheceu "+one);
   foreach(var none in new[]{"","Olá, tudo bem? 10 → 20 · “x” © ✓","☀","1 2 3","\ue70d"})Check(!Emoji.In(none),"trocou um texto comum: "+none);

   const string asked="Bom dia 😀👍🏽 tudo certo ❤️";
   var turn=new JsonObject{["id"]="emoji-test",["state"]="succeeded",["prompt"]=asked,["tail"]="# Pronto 😀\n\nFeito com **cuidado ❤️** e [veja 👨‍💻](https://example.com). `😀`\n\n| Item 🇧🇷 | Nota |\n| --- | --- |\n| Um | 1️⃣ |\n\n```\n😀\n```",["steps"]=new JsonArray(),["flow"]=new JsonArray()};
   var title=OneLine(Label("Equipe 😀",15,true));var plain=Label("Sem figuras");var mixed=new TextBlock();mixed.Inlines.Add(new Run("Nome "));mixed.Inlines.Add(new Run("forte 😀"){FontWeight=FontWeights.Bold});
   var body=new StackPanel{Width=640,Margin=new Thickness(40),VerticalAlignment=VerticalAlignment.Top};var card=(FrameworkElement)ChatTurn(turn);
   foreach(var part in new UIElement[]{title,plain,mixed,card,TaskBubble("Só texto","")})body.Children.Add(part);
   Show(body);await Idle();await Idle();
   Check(Signs(title)==1&&AutomationProperties.GetName(title)=="Equipe 😀","o título ficou sem a figura.");
   Check(plain.Text=="Sem figuras"&&plain.Inlines.Count==1,"mexeu em um texto comum.");
   Check(Signs(mixed)==1&&mixed.Inlines.OfType<Span>().Any(s=>s.FontWeight==FontWeights.Bold),"a figura perdeu o negrito.");
   title.Text="Equipe ❤️";await Idle();Check(Signs(title)==1&&Descendants<Emoji.Sign>(title).Single().Text=="❤️","a figura não acompanhou o novo texto.");
   title.Text="Equipe";await Idle();Check(Signs(title)==0&&title.Text=="Equipe","a figura antiga ficou.");title.Text="Equipe 👍🏽 de produto";await Idle();

   var views=Descendants<RichTextBox>(card).ToList();var mine=views.Single(v=>AutomationProperties.GetName(v)==asked);var answer=views.Single(v=>v!=mine&&Signs(v)>0);
   Check(Signs(mine)==3,"seu pedido mostrou "+Signs(mine)+" de 3.");Check(Signs(answer)==5,"a resposta mostrou "+Signs(answer)+" de 5; o código deve ficar como está.");
   Check(mine.ActualWidth is >150 and <420,"o balão não acompanhou o texto: "+mine.ActualWidth);
   Check(((SolidColorBrush)mine.Foreground).Color==Tone("Ink").Color,"o balão ficou com outra cor de texto.");
   Check(Emoji.Copy(mine.Document.ContentStart,mine.Document.ContentEnd).Trim()==asked,"copiar o pedido perdeu algo: "+Emoji.Copy(mine.Document.ContentStart,mine.Document.ContentEnd));
   var copied=Emoji.Copy(answer.Document.ContentStart,answer.Document.ContentEnd);Check(copied.Contains("Feito com cuidado ❤️ e veja 👨‍💻. 😀")&&copied.Contains("Item 🇧🇷\tNota\r\n"),"copiar a resposta perdeu algo: "+copied);
   Check(Descendants<TextBox>(body).Any(t=>t.Text=="Só texto"),"um pedido sem emoji deixou de ser texto comum.");
   int real=Array.IndexOf(args,"--emoji-file");
   if(real>=0){
    Emoji.Reload(args[real+1]);body.Children.Clear();turn["prompt"]="Bom dia 😀👍🏽 tudo certo ❤️ vamos planejar a semana 🚀";
    turn["tail"]="# Plano da semana 🗓️\n\nOi! 👋 Separei em **três partes 💡** e já deixei [o resumo 📎](https://example.com) pronto.\n\n- ✅ Revisar a proposta\n- ⏳ Responder a equipe 👩🏽‍💻👨‍👩‍👧\n- 🎉 Fechar a semana 🇧🇷\n\n| Dia ☀️ | Tarefa |\n| --- | --- |\n| Segunda 1️⃣ | Reunião 📞 |";
    var name=OneLine(Label("🎨 Equipe de design",17,true));var small=Muted("Última mensagem: ficou ótimo 😍🔥 · agora",12);foreach(var part in new UIElement[]{name,small,(UIElement)ChatTurn(turn),TaskBubble("Pode enviar 🙌","")})body.Children.Add(part);
    await Idle();await Idle();
   }
   await Screenshot("--emoji-screenshot");
  }finally{page.Content=kept;Emoji.Reload("");try{Directory.Delete(folder,true);}catch(IOException){/* The pack can still be open; Windows clears the temporary folder. */}}
  await Idle();
 }
}
