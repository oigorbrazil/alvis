using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;

public partial class MainWindow
{
 // A movable window over the open chats. Paging changes only the visual tree.
 sealed class SplitDeck
 {
  public readonly List<SplitChat> Items=[];
  public readonly Grid Columns=new();
  public int Next,First,Visible;
  public bool Hidden;
 }
 readonly Dictionary<string,SplitDeck> splits=[];
 Button? splitButton,splitChooser,splitPrev,splitNext;
 bool SplitVisible=>contextOpen&&contextPane?.Content is Grid{Tag:SplitDeck};
 bool exitingSplits;
 SplitDeck? Deck=>splits.GetValueOrDefault(agent);

 UIElement SplitTools()
 {
  splitButton=BarButton("Repartir chat",Symbol("split-chat",18),AddSplit);
  splitPrev=BarButton("Divisão anterior",Symbol("chevron-left",14),()=>MoveSplit(-1),22);
  splitNext=BarButton("Próxima divisão",Symbol("chevron",14),()=>MoveSplit(1),22);
  splitChooser=BarButton("Alternar divisões",Label("",12),ChooseSplit,56);
  PaintSplit();
  var tools=Across(splitPrev,splitChooser,splitNext,splitButton);
  if(VoiceChat)tools.Visibility=Visibility.Collapsed;
  return tools;
 }
 void PaintSplit()
 {
  if(splitButton is null||splitChooser is null||splitPrev is null||splitNext is null)return;
  var group=Deck;
  int count=group?.Items.Count??0, start=group?.First??0, end=Math.Min(count,start+(group?.Visible??1));
  splitChooser.Visibility=count>0?Visibility.Visible:Visibility.Collapsed;
  splitPrev.Visibility=splitNext.Visibility=count>1&&end-start<count?Visibility.Visible:Visibility.Collapsed;
  splitPrev.IsEnabled=start>0;splitNext.IsEnabled=end<count;
  splitChooser.Content=Muted(!SplitVisible?$"{count}":end>start+1?$"{start+1}–{end}/{count}":$"{start+1}/{count}",12);
  splitChooser.ToolTip=SplitVisible?"Alternar divisões ou voltar ao chat principal":"Mostrar divisões";
  splitButton.Background=SplitVisible?Tone("Selection"):System.Windows.Media.Brushes.Transparent;
  splitButton.ToolTip="Repartir chat";
  AutomationProperties.SetItemStatus(splitButton,count==0?"":$"{count} em aberto");
 }
 void ChooseSplit()
 {
  if(Deck is not {} group)return;
  if(!SplitVisible){ShowSplit(group);return;}
  var menu=new ContextMenu{PlacementTarget=splitChooser};
  menu.Items.Add(Choice("Só o chat principal","chat",()=>{group.Hidden=true;HideChatPanel();prompt?.Focus();return Task.CompletedTask;},Run));
  menu.Items.Add(new Separator());
  foreach(var side in group.Items)menu.Items.Add(Choice($"#{side.Number}  {side.Title.Text}"+(!side.Work.IsCompleted?" · Em andamento":""),
    side.Surface.IsVisible?"check":"chat",()=>{RevealSplit(group,side);return Task.CompletedTask;},Run));
  menu.IsOpen=true;
 }
 void MoveSplit(int step)
 {
  if(Deck is not {} group)return;
  group.First=Math.Clamp(group.First+step,0,Math.Max(0,group.Items.Count-group.Visible));
  ShowSplit(group);
 }
 void AddSplit()
 {
  if(VoiceChat||contextPane is null||chatGrid is null||page.Content!=chatGrid||exitingSplits)return;
  var group=Deck??new SplitDeck();
  var side=new SplitChat(workspace,project,agent,++group.Next);
  BuildSplit(side);
  splits[agent]=group;group.Items.Add(side);
  RevealSplit(group,side);
 }
 void RevealSplit(SplitDeck group,SplitChat side)
 {
  group.First=group.Items.IndexOf(side);
  ShowSplit(group);side.Draft.Focus();
 }
 void ShowSplit(SplitDeck group)
 {
  if(panelBody is not null)HideChatPanel();
  group.Hidden=agentRosterOpen=false;
  if(group.Columns.Parent is ContentControl previous&&previous!=contextPane)previous.Content=null;
  group.Columns.Tag=group;contextPane!.Content=group.Columns;
  contextOpen=true;ArrangeChat();PaintPanelButton();
 }
 void ArrangeSplits(double room,bool main)
 {
  if(!SplitVisible||Deck is not {} group)return;
  var grid=group.Columns;
  int slots=Math.Clamp((int)(room/360)-(main?1:0),1,group.Items.Count);
  group.First=Math.Clamp(group.First,0,group.Items.Count-slots);
  var selected=group.Items.Skip(group.First).Take(slots).Select(s=>s.Surface).ToList();
  if(grid.Children.OfType<Border>().SequenceEqual(selected)){
   if(group.Visible>1&&chatGrid!.ColumnDefinitions[3].Width.Value==1)
    chatGrid.ColumnDefinitions[3].Width=new GridLength(slots,GridUnitType.Star);
   PaintSplit();return;
  }
  group.Visible=slots;
  grid.Children.Clear();grid.ColumnDefinitions.Clear();
  foreach(var surface in selected){
   if(grid.ColumnDefinitions.Count>0){
    var divider=new GridSplitter{Width=5,HorizontalAlignment=HorizontalAlignment.Stretch,Background=System.Windows.Media.Brushes.Transparent,
      ResizeBehavior=GridResizeBehavior.PreviousAndNext};
    Grid.SetColumn(divider,grid.ColumnDefinitions.Count);grid.Children.Add(divider);
    grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(5)});
   }
   Grid.SetColumn(surface,grid.ColumnDefinitions.Count);grid.Children.Add(surface);
   grid.ColumnDefinitions.Add(new ColumnDefinition{MinWidth=slots==1?0:300,Width=new GridLength(1,GridUnitType.Star)});
  }
  chatGrid!.ColumnDefinitions[3].Width=new GridLength(slots,GridUnitType.Star);
  PaintSplit();
 }
 async Task<bool> CloseAgentSplits(string id)
 {
  if(splits.TryGetValue(id,out var group))
   foreach(var side in group.Items.ToArray())if(!await CloseSplit(side))return false;
  return true;
 }
 async Task ExitWithSplits()
 {
  if(exitingSplits)return;
  exitingSplits=true;
  await Task.Yield();
  try{
   foreach(var id in splits.Keys.ToArray())if(!await CloseAgentSplits(id)){quitting=false;return;}
   Close();
  }finally{exitingSplits=false;}
 }
}
