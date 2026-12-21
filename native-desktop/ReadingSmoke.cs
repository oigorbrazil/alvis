using System.IO;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 // What is read aloud, and the download of the voice from a site made here: nothing is played and nothing leaves the computer.
 async Task ExerciseReading()
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  async Task Until(Func<bool> ready,string message){for(var start=DateTime.UtcNow;!ready();){if(DateTime.UtcNow-start>TimeSpan.FromSeconds(10))throw new IOException(message+" "+lastActionError);await Task.Delay(25);}}
  static string Seen(DependencyObject view)=>string.Join(" ",Descendants<TextBlock>(view).Select(b=>b.Text));
  foreach(var (text,said) in new[]{
   ("Escreva para ana.souza@exemplo.com.br hoje.","Escreva para um e-mail hoje."),("Ligue para (11) 98765-4321.","Ligue para um telefone."),("O número é +55 11 98765 4321, certo?","O número é um telefone, certo?"),("Meu celular é 98765-4321.","Meu celular é um telefone."),
   ("Veja https://exemplo.com/a?token=abc agora.","Veja um link agora."),("A senha é girassol.","A senha é algo que não leio em voz alta."),("A senha do Wi-Fi é Casa1234, anota.","A senha do Wi-Fi é algo que não leio em voz alta, anota."),("Senha:\n• flor azul\nPronto.","Senha:\n• algo que não leio em voz alta\nPronto."),("Anote o PIN 4821.","Anote o PIN, algo que não leio em voz alta."),
   ("O código de verificação é 482913.","O código de verificação é algo que não leio em voz alta."),("CPF 123.456.789-09 e cartão 4111 1111 1111 1111.","CPF um CPF e cartão um número de cartão."),
   ("Use ghp_abcdefgh12345678 no painel.","Use uma chave no painel."),("O valor é aB3dE5fG7hJ9kL1mN3pQ5r.","O valor é uma chave.")}){
   var got=Aloud.Safe(text);Check(got==said,$"A leitura diria: {got}");Check(Aloud.Safe(got)==got,"A segunda passagem mudou o texto: "+got);}
  foreach(var text in new[]{"A senha é obrigatória.","A chave é entender o projeto.","O dólar está a R$ 5,74 e o bitcoin, a R$ 276.900.","De 2024-2026 foram 1.234.567 pedidos em 12/12/2026 às 23:50.","O arquivo relatorio-2026-dezembro-final está pronto.","São 98% de 12345 pedidos.","Revise o token do projeto."})Check(Aloud.Safe(text)==text,"A leitura perdeu uma frase comum: "+Aloud.Safe(text));
  // The value may come in the next sentence, or be half written.
  Check(string.Join("|",Sentences(Aloud.Safe("Pronto. A senha é:\n\nGirassol77. Guarde bem."),true))=="Pronto.|A senha é:|algo que não leio em voz alta.|Guarde bem.","A senha na linha de baixo seria lida.");

  foreach(var (text,said) in new[]{
   ("O total foi de R$ 1.299,90, em 12x de R$ 108,33.","O total foi de mil duzentos e noventa e nove reais e noventa centavos, em doze vezes de cento e oito reais e trinta e três centavos."),("R$ 1 mil, R$ 2,5 milhões, R$ 0,05 e R$ 1.","mil reais, dois vírgula cinco milhões de reais, cinco centavos e um real."),
   ("Dia 01/03, às 14:30, ou 05/11/2026 das 8h às 18h30.","Dia primeiro de março, às quatorze e trinta, ou cinco de novembro de dois mil e vinte e seis das oito horas às dezoito e trinta."),("Subiu -3,2% e +10%.","Subiu menos três vírgula dois por cento e mais dez por cento."),
   ("São 557 testes, 2.200 pessoas e 1 problema.","São quinhentos e cinquenta e sete testes, duas mil e duzentas pessoas e um problema."),("Tem 2,7 GB, 35 °C e 80 km/h.","Tem dois vírgula sete gigabytes, trinta e cinco graus Celsius e oitenta quilômetros por hora."),
   ("A 21ª edição, nº 10, versão 2.0.4, ficou em 1º.","A vigésima primeira edição, número dez, versão dois ponto zero ponto quatro, ficou em primeiro."),("De 10-12 itens.","De dez a doze itens."),("Código 007 em x64 e 1.5.","Código zero zero sete em x sessenta e quatro e um ponto cinco."),
   ("1.000.001 e 12345678901234567890","um milhão e um e um dois três quatro cinco seis sete oito nove zero um dois três quatro cinco seis sete oito nove zero"),("Sem número nenhum.","Sem número nenhum.")}){
   var got=SpokenNumbers.Spell(text);Check(got==said,"Por extenso ficaria: "+got);}
  var pieces=LocalVoice.Pieces("Curta. Outra curta!\n"+string.Join(" ",Enumerable.Repeat("palavra",90))+".");Check(pieces.All(p=>p.Length is >0 and <=300)&&pieces[0]=="Curta. Outra curta!"&&string.Concat(pieces).Count(c=>c=='p')==90,"O texto longo foi cortado errado: "+string.Join("|",pieces));
  var tone=Enumerable.Range(0,LocalVoice.Rate/4).Select(i=>.5f*MathF.Sin(i*.06f)).ToArray();var metal=LocalVoice.Metal(tone,1);Check(metal.Length==tone.Length&&metal.Max(Math.Abs)<=.981f&&!metal.SequenceEqual(tone)&&LocalVoice.Metal(tone,0)==tone,"O efeito metálico saiu errado.");

  using var site=new HttpListener();int port=Random.Shared.Next(20000,60000);site.Prefixes.Add($"http://127.0.0.1:{port}/");site.Start();int asked=0;
  async Task Serve()
  {
   while(site.IsListening){
    HttpListenerContext call;try{call=await site.GetContextAsync();}catch(Exception e)when(e is HttpListenerException or ObjectDisposedException){return;}
    try{call.Response.OutputStream.Write(Encoding.UTF8.GetBytes(++asked==1?"outro":"vozes"));call.Response.Close();}catch(Exception e)when(e is HttpListenerException or ObjectDisposedException or IOException){}
   }
  }
  var serving=Serve();readAloud.Clear();var (home,files,from,stand)=(LocalVoiceModel.Folder,LocalVoiceModel.Files,LocalVoiceModel.Address,LocalVoice.Stand);
  LocalVoice.Stand=null;LocalVoiceModel.Folder=Path.Combine(Path.GetDirectoryName(voiceFile)!,"local");LocalVoiceModel.Address=$"http://127.0.0.1:{port}/";LocalVoiceModel.Files=[("a/um.bin",5,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("vozes"u8)))];
  try{
   await Navigate("Voz");ComboBox Pick(string name)=>Descendants<ComboBox>(page).Single(b=>AutomationProperties.GetName(b)==name);bool Has(string name)=>Descendants<ComboBox>(page).Any(b=>AutomationProperties.GetName(b)==name);
   Button Named(string name)=>Descendants<Button>(page).Single(b=>AutomationProperties.GetName(b)==name);void Press(string name)=>Named(name).RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
   async Task Shot(string flag,string button){Named(button).BringIntoView();await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);await Screenshot(flag);}
   // The choices of the voices that are gone leave the file, with the key that was there.
   var old=(JsonObject)voice.DeepClone();foreach(var key in goneVoice)old[key]="resto";SaveVoice(old);Check(!File.ReadAllText(voiceFile).Contains("resto"),"Sobrou algo das vozes antigas no arquivo.");
   // Without the download nothing is read, and nobody waits for it.
   await VoicePage("audio");await Until(()=>operations==0&&Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b)=="Baixar (400 MB)"),"Faltou o botão para baixar a voz.");
   Check(!Has("Voz da leitura")&&Seen(page).Contains("Hugging Face")&&!Seen(page).Contains("ElevenLabs")&&!Seen(page).Contains("voz do Windows"),"A tela oferece outra voz ou não diz de onde ela vem.");Speak("Antes.");Check(readingNow==0&&readAloud.Count==0,"Leu sem ter a voz.");await Shot("--voice-local-setup-screenshot","Baixar (400 MB)");
   // A wrong file is refused.
   Press("Baixar (400 MB)");await Until(()=>readingModel.Error.Contains("não confere"),"Um arquivo errado passou.");Check(!CanRead,"A voz ficou pronta com um arquivo errado.");
   Press("Baixar (400 MB)");await Until(()=>operations==0&&CanRead&&Has("Voz da leitura"),"A voz não ficou pronta depois do download.");
   Check(Pick("Voz da leitura").Items.Count==10&&LocalName=="M1"&&LocalVoice.Voices[0].Name.StartsWith("Alvis"),"As vozes saíram erradas.");Pick("Voz da leitura").SelectedIndex=7;Pick("Efeito na voz").SelectedIndex=1;await Until(()=>operations==0&&S(voice,"localVoice")=="F3"&&S(voice,"localEffect")=="leve","A escolha da voz não foi guardada.");await Shot("--voice-local-screenshot","Ouvir um exemplo");
   var said=new List<string>();LocalVoice.Stand=(text,name,_,effect)=>{said.Add(name+" "+effect+" "+text);return text.Contains("falhe")?throw new IOException("A voz não funcionou."):new byte[200];};
   // After a failure the rest is not read, the problem is shown, and the next reading tries again.
   Speak("São 2 páginas, ana@exemplo.com.");Speak("Agora falhe.",true);Speak("E siga.",true);await Until(()=>readingNow==0,"A leitura ficou presa na falha.");
   Check(said.SequenceEqual(["F3 leve São duas páginas, um e-mail.","F3 leve Agora falhe."])&&readAloud.SequenceEqual(["São 2 páginas, um e-mail."])&&readingProblem.Contains("não funcionou"),"A voz leu outra coisa: "+string.Join("|",said)+" "+string.Join("|",readAloud));
   await VoicePage("audio");await Until(()=>Has("Voz da leitura")&&Seen(page).Contains("não funcionou"),"O problema da voz não apareceu na tela.");
   readAloud.Clear();Speak("De novo.");await Until(()=>readingNow==0,"A leitura não terminou.");Check(readAloud.SequenceEqual(["De novo."])&&readingProblem=="","A leitura não voltou depois da falha.");
   // Interrupted: what was waiting is not read.
   readAloud.Clear();Speak("Quatro.");Speak("Cinco.",true);Hush();Check(readingNow==0,"A interrupção não zerou a leitura.");await Task.Delay(300);Check(readAloud.Count==0,"A leitura continuou depois de parar: "+string.Join("|",readAloud));
  }finally{(LocalVoiceModel.Folder,LocalVoiceModel.Files,LocalVoiceModel.Address,LocalVoice.Stand)=(home,files,from,stand);site.Stop();await serving;readAloud.Clear();readingProblem="";}
 }
}
