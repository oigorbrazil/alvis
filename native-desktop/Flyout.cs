using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;
// A panel that opens over the page next to a button, for what does not fit in a menu. It closes with Esc or a click outside.
public partial class MainWindow
{
 Popup? flyout;FrameworkElement? flyoutFrom,flyoutClicked;
 void CloseFlyout(){if(flyout is {IsOpen:true} open)open.IsOpen=false;}
 bool FlyoutOpen(FrameworkElement from)=>flyout?.IsOpen==true&&flyoutFrom==from;
 void OpenFlyout(FrameworkElement from,string name,FrameworkElement content,double width,bool above=true,bool right=false)
 {
  // The click that closes it is the same one that would open it again.
  if(flyoutClicked==from){flyoutClicked=null;return;}
  bool again=FlyoutOpen(from);CloseFlyout();if(again)return;
  var face=new Border{Child=content,Width=width,Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),UseLayoutRounding=true,SnapsToDevicePixels=true};
  face.SetResourceReference(LayoutTransformProperty,"Zoom");face.SetResourceReference(TextElement.ForegroundProperty,"Ink");TextElement.SetFontFamily(face,FontFamily);TextOptions.SetTextFormattingMode(face,TextOptions.GetTextFormattingMode(this));
  AutomationProperties.SetName(face,name);KeyboardNavigation.SetTabNavigation(face,KeyboardNavigationMode.Cycle);KeyboardNavigation.SetDirectionalNavigation(face,KeyboardNavigationMode.Contained);
  const double gap=6;
  var popup=flyout=new Popup{Child=face,PlacementTarget=from,AllowsTransparency=true,StaysOpen=false,Placement=PlacementMode.Custom,CustomPopupPlacementCallback=(size,place,_)=>{
   double x=right?place.Width-size.Width:0;CustomPopupPlacement At(bool up)=>new(new Point(x,up?-size.Height-gap:place.Height+gap),PopupPrimaryAxis.Horizontal);return [At(above),At(!above)];}};
  flyoutFrom=from;
  popup.Closed+=(_,_)=>{flyoutClicked=from.IsMouseOver&&Mouse.LeftButton==MouseButtonState.Pressed?from:null;if(flyout==popup)flyout=null;};
  face.PreviewKeyDown+=(_,e)=>{if(e.Key!=Key.Escape||Descendants<ComboBox>(face).Any(b=>b.IsDropDownOpen))return;e.Handled=true;popup.IsOpen=false;from.Focus();};
  popup.Opened+=(_,_)=>face.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
  popup.IsOpen=true;
 }
}
