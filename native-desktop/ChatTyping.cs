using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
// The answer appears word by word while the agent writes, the way Claude shows it, instead of in blocks at each refresh.
// The service already sends the text as it comes; here it is let out a few words at a time, faster when much is waiting.
public partial class MainWindow
{
 readonly Dictionary<string,int> typedUpTo=[];
 readonly HashSet<string> typedLive=[];
 readonly Dictionary<string,(StackPanel Body,UIElement Text,string Full)> typing=[];
 DispatcherTimer? typingClock;
 const int TypingTick=45;
 // The part of the answer that goes on screen now. Answers already finished when the chat opened appear whole.
 string Typed(JsonNode turn,string full,bool working)
 {
  string id=S(turn,"id");
  if(Smoke||id==""||full==""||SystemParameters.ClientAreaAnimation==false)return full;
  if(working)typedLive.Add(id);
  if(!typedLive.Contains(id))return full;
  int shown=Math.Min(typedUpTo.GetValueOrDefault(id),full.Length);
  if(shown>=full.Length){if(!working)typedLive.Remove(id);return full;}
  return full[..shown];
 }
 // Keeps letting out the rest of this answer into the place where it is shown.
 void KeepTyping(string id,StackPanel body,UIElement text,string full)
 {
  typing[id]=(body,text,full);
  typingClock??=new DispatcherTimer(TimeSpan.FromMilliseconds(TypingTick),DispatcherPriority.Background,(_,_)=>TypeStep(),Dispatcher);
  typingClock.Start();
 }
 void TypeStep()
 {
  bool bottom=historyScroll is {} scroll&&scroll.ScrollableHeight-scroll.VerticalOffset<45;
  foreach(var (id,(body,text,full)) in typing.ToList()){
   int at=body.Children.IndexOf(text);int shown=Math.Min(typedUpTo.GetValueOrDefault(id),full.Length);
   if(at<0||shown>=full.Length){typing.Remove(id);continue;}
   // About 25 words a second, plus a share of what is waiting, so a big block catches up in about a second.
   int waiting=Words(full,shown);int step=Math.Max(1,(int)Math.Ceiling(waiting/(1000.0/TypingTick)));
   int next=Advance(full,shown,step);typedUpTo[id]=next;
   var shownText=MarkdownView.Render(full[..next],chat:true);body.Children[at]=shownText;typing[id]=(body,shownText,full);
   if(next>=full.Length)typing.Remove(id);
  }
  if(bottom)historyScroll?.ScrollToEnd();
  if(typing.Count==0)typingClock?.Stop();
 }
 static int Words(string text,int from){int count=0;bool inWord=false;for(int i=from;i<text.Length;i++){bool space=char.IsWhiteSpace(text[i]);if(!space&&!inWord)count++;inWord=!space;}return count;}
 // Moves past the next words, keeping the space after the last one out so the text never ends in a half word.
 static int Advance(string text,int from,int words)
 {
  int i=from;
  for(int w=0;w<words&&i<text.Length;w++){while(i<text.Length&&char.IsWhiteSpace(text[i]))i++;while(i<text.Length&&!char.IsWhiteSpace(text[i]))i++;}
  return i;
 }
}
