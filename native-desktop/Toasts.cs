using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Alvis.Native;
// Every change answers with a small card over the page, at the top of the window. The page never moves to make room for it.
public partial class MainWindow
{
 const int ToastLimit=3;
 // Keeps the last message, for whoever asks what was said. It is not on the screen.
 readonly TextBlock status=new();
 readonly StackPanel toasts=new(){HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(16,12,16,0)};
 string told="";bool warning;
 void UseToasts()=>System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock)).AddValueChanged(status,(_,_)=>Toast(status.Text));
 // What this action changed. Said when it ends well, unless it has something better to say.
 void Told(string text){if(operations>0)told=text;}
 void TellChange(){var text=told;told="";if(text!=""&&lastActionError is null&&status.Text=="")status.Text=text;}
 void Warn(string text){warning=true;try{status.Text=text;}finally{warning=false;}}
 static readonly Dictionary<string,string> changes=new()
 {
  ["add-agent"]="Agente criado.",["add-folder"]="Pasta adicionada.",["add-project"]="Projeto adicionado.",["add-workspace"]="Perfil criado.",["rename-chat"]="Conversa renomeada.",
  ["rename-workspace"]="Perfil renomeado.",["move-project"]="Projeto movido.",["primary-folder"]="Pasta principal alterada.",["restore"]="Restaurado.",["purge"]="Apagado de vez."
 };
 static string Change(string action,System.Text.Json.Nodes.JsonObject data)=>action switch{
  "pin-chat"=>True(data,"pinned")?"Conversa fixada no topo.":"Conversa desafixada.",
  "archive-chat"=>True(data,"archived")?"Conversa arquivada.":"Conversa restaurada.",
  "task-status"=>True(data,"closed")?"Tarefa concluída.":"Tarefa reaberta.",
  "checkpoint" when data.ContainsKey("fields")=>"Checkpoint salvo.",
  "memory"=>S(data,"operation") switch{"save"=>"Memória salva.","delete"=>"Memória excluída.",_=>""},
  "group"=>S(data,"op") switch{"save"=>"Grupo salvo.","folder"=>S(data,"id")==""?"Pasta criada.":"Pasta renomeada.","move"=>"Lugar na lista alterado.","unfolder"=>"Pasta removida.","delete"=>"Grupo excluído.",_=>""},
  "permissions" when data.ContainsKey("agent")||data.ContainsKey("new_agents")||data.ContainsKey("new_automations")=>"Permissão salva.",
  "file"=>S(data,"operation") switch{"favorite"=>True(data,"on")?"Nos favoritos.":"Fora dos favoritos.","rename"=>"Pasta renomeada.",_=>""},
  "connector"=>S(data,"operation") switch{"permission"=>"Permissão da conexão salva.","agents"=>"Agentes da conexão salvos.","refresh"=>"Ações atualizadas.",_=>""},
  "workflow"=>S(data,"operation") switch{"rename"=>"Workflow renomeado.","duplicate"=>"Workflow duplicado.",_=>""},
  _=>changes.GetValueOrDefault(action,"")
 };

 void Toast(string text)
 {
  // "Fazendo a cópia…" stays until the next message says how it went.
  foreach(var working in toasts.Children.OfType<Border>().Where(b=>b.Tag is "working").ToList())DropToast(working);
  if(text=="")return;
  foreach(var same in toasts.Children.OfType<Border>().Where(b=>b.Tag is string said&&said==text).ToList())RemoveToast(same);
  bool bad=warning,busy=text.EndsWith('…');
  var card=ToastCard(text,bad?"alert":busy?"refresh":"check",bad?"Danger":busy?"Muted":"Good",null);card.Tag=busy?"working":text;
  AddToast(card,busy?TimeSpan.Zero:TimeSpan.FromSeconds(Math.Clamp((bad?6:3)+text.Length/18.0,4,14)));
 }
 Border ToastCard(string text,string icon,string tone,Button? action)
 {
  var line=new DockPanel();var mark=Symbol(icon,16,Tone(tone));mark.Margin=new Thickness(0,0,10,0);mark.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);
  var card=new Border{Child=line,Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(14,8,8,8),Margin=new Thickness(0,0,0,8),MaxWidth=520,HorizontalAlignment=HorizontalAlignment.Center,
   Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=22,ShadowDepth=4,Direction=270,Opacity=.24,Color=Colors.Black}};
  var close=BarButton("Dispensar aviso",Symbol("close",12),()=>{if(action is null)DropToast(card);else HideUndo();},26,26);close.VerticalAlignment=VerticalAlignment.Center;close.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(close,Dock.Right);line.Children.Add(close);
  if(action is not null){DockPanel.SetDock(action,Dock.Right);line.Children.Add(action);}
  var words=Label(text,13.5);words.TextWrapping=TextWrapping.Wrap;words.VerticalAlignment=VerticalAlignment.Center;words.MaxHeight=120;words.TextTrimming=TextTrimming.CharacterEllipsis;line.Children.Add(words);
  TextBlock.SetForeground(card,Tone("Ink"));AutomationProperties.SetName(card,text);AutomationProperties.SetLiveSetting(words,AutomationLiveSetting.Polite);
  words.Loaded+=(_,_)=>(UIElementAutomationPeer.FromElement(words)??UIElementAutomationPeer.CreatePeerForElement(words))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
  return card;
 }
 void AddToast(Border card,TimeSpan life)
 {
  // Under the ones that are leaving, which would otherwise be pushed down on their way up.
  toasts.Children.Insert(toasts.Children.OfType<Border>().TakeWhile(Leaving).Count(),card);
  foreach(var old in toasts.Children.OfType<Border>().Where(b=>b!=undoBar&&!Leaving(b)).Skip(ToastLimit).ToList())DropToast(old);
  CoverSite();
  if(SystemParameters.ClientAreaAnimation&&!Smoke){
   var move=new TranslateTransform(0,-14);card.RenderTransform=move;
   move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,TimeSpan.FromMilliseconds(180)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
  }
  if(life>TimeSpan.Zero)_=LeaveToast(card,life);
 }
 bool toastsMove; // a test that wants to see the way out
 static bool Leaving(Border card)=>!card.IsHitTestVisible;
 void RemoveToast(Border card){toasts.Children.Remove(card);CoverSite();}
 // Leaves the way it came, upwards, and the ones below take its place.
 void DropToast(Border card)
 {
  if(Leaving(card))return;if(Smoke&&!toastsMove||!card.IsLoaded||!toasts.Children.Contains(card)){RemoveToast(card);return;}SlideOut(card);
 }
 void SlideOut(Border card)
 {
  if(!SystemParameters.ClientAreaAnimation){RemoveToast(card);return;}
  card.IsHitTestVisible=false;card.Tag=null;
  double from=(card.RenderTransform as TranslateTransform)?.Y??0,seen=card.Opacity,tall=card.ActualHeight,spent=0;var room=card.Margin;TimeSpan last=default;bool gone=false;
  var rise=new TranslateTransform(0,from);card.RenderTransform=rise;
  // One picture moves, instead of letters drawn again at every position.
  card.CacheMode=new BitmapCache(VisualTreeHelper.GetDpi(card).DpiScaleX);
  static double Ease(double t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}
  // Told by the frames drawn and not by the clock: undoing something rebuilds the page, and that pause used to eat the whole movement.
  void Frame(object? sender,EventArgs e)
  {
   var now=((RenderingEventArgs)e).RenderingTime;if(now==last)return;if(last!=default)spent+=Math.Min((now-last).TotalMilliseconds,20);last=now;double t=spent/480;
   rise.Y=from-(tall+20)*Ease(t);card.Opacity=seen*(1-Ease((t-.15)/.85));
   card.Margin=new Thickness(room.Left,room.Top,room.Right,room.Bottom-(tall+room.Bottom)*Ease((t-.3)/.7));if(t>=1)Gone();
  }
  void Gone(){if(gone)return;gone=true;CompositionTarget.Rendering-=Frame;RemoveToast(card);}
  CompositionTarget.Rendering+=Frame;_=Late();async Task Late(){await Task.Delay(4000);Gone();} // a hidden window draws nothing
 }
 // Never while the pointer or the keyboard is on it.
 async Task LeaveToast(Border card,TimeSpan life)
 {
  for(var left=life;left>TimeSpan.Zero;){await Task.Delay(200);if(!toasts.Children.Contains(card)||Leaving(card))return;if(!card.IsMouseOver&&!card.IsKeyboardFocusWithin)left-=TimeSpan.FromMilliseconds(200);}
  DropToast(card);
 }
}
