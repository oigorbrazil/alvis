using System.Buffers.Binary;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Alvis.Native;

public partial class MainWindow
{
    sealed partial class SharePage
    {
        readonly CheckBox pointer=new(){Content="Mouse"},keyboard=new(){Content="Teclado"},listen=new(){Content="Áudio"};
        readonly CheckBox shareClip=new(){Content="Área de transferência",ToolTip="Trocar novas cópias de texto, imagens, arquivos e pastas inteiras enquanto a sessão estiver ativa. Evite copiar senhas."};
        readonly TextBlock clipInfo=Muted("",12);
        RemoteClipboard? clipboard;
        bool blockPaste;
        readonly WrapPanel remoteTools=new(){Visibility=Visibility.Collapsed};
        readonly TextBlock help=Muted("",12);
        RemoteSound? output;
        RemoteRights offered;
        bool pointerOn=>pointer.IsChecked==true && offered.HasFlag(RemoteRights.Mouse);
        bool keysOn=>keyboard.IsChecked==true && offered.HasFlag(RemoteRights.Keyboard);
        bool activeInput=>pointerOn||keysOn;
        bool remoteFocus;
        int pendingCommands;
        long lastMove;

        async void Command(byte[] data)
        {
            if(link is not {Internet:true} current || image.Source==null)return;
            if(pendingCommands>=64){Stop("Controle interrompido por demora na conexão.");return;}
            pendingCommands++;
            try{await current.Send("control "+Convert.ToBase64String(data));}
            catch(Exception){if(current==link)Stop("Controle interrompido.");}
            finally{pendingCommands--;}
        }
        void ReleaseInput()
        {
            AbortPull();blockPaste=false;
            if(remoteFocus){remoteFocus=false;Command([0]);}
            if(image.IsMouseCaptured)image.ReleaseMouseCapture();
        }
        void UpdateMode()
        {
            state.Text=activeInput?"Ao vivo · controle remoto":"Ao vivo · somente visualização";
            if(full!=null)full.Title="Alvis · "+state.Text;
            help.Text=activeInput?"Clique na imagem para controlar. Esc devolve o controle a este PC.":"";
        }
        void BindRemote()
        {
            foreach(var box in new[]{pointer,keyboard,listen,shareClip,dragFiles}){
                box.Style=SwitchStyle;box.Margin=new Thickness(0,0,12,6);
                AutomationProperties.SetName(box,box.Content.ToString()!);
                remoteTools.Children.Add(box);
            }
            help.Margin=new Thickness(2,0,0,6);remoteTools.Children.Add(help);
            clipInfo.Margin=help.Margin;
            remoteTools.Children.Add(clipInfo);
            shareClip.Checked+=(_,_)=>{
                if(!offered.HasFlag(RemoteRights.Clipboard) || link?.Internet!=true || image.Source==null)
                {shareClip.IsChecked=false;return;}
                clipInfo.Text="Conectando a área de transferência…";
                Tab.Content=Across(Symbol("laptop",18,Tone("Accent")),Label("  Tela e área de transferência",13,true));
                Command([13]);
            };
            shareClip.Unchecked+=(_,_)=>{
                clipboard?.Dispose();clipboard=null;clipInfo.Text="";
                if(link!=null)Tab.Content=Across(Symbol("laptop",18,Tone("Accent")),Label("  Tela em uso",13,true));
                if(offered.HasFlag(RemoteRights.Clipboard))Command([14]);
            };
            BindDrop();
            image.Focusable=true;
            image.FocusVisualStyle=null;
            win.Deactivated+=LostWindow;
            foreach(var toggle in new[]{pointer,keyboard}){
                toggle.Checked+=(_,_)=>{UpdateMode();image.Focus();};
                toggle.Unchecked+=(_,_)=>{ReleaseInput();UpdateMode();};
            }
            listen.Checked+=(_,_)=>{
                if(!offered.HasFlag(RemoteRights.Audio))return;
                output=new RemoteSound();Command([11]);
            };
            listen.Unchecked+=(_,_)=>{
                output?.Dispose();output=null;
                if(offered.HasFlag(RemoteRights.Audio))Command([12]);
            };
            image.LostKeyboardFocus+=(_,_)=>ReleaseInput();
            image.LostMouseCapture+=(_,_)=>{if(Mouse.LeftButton==MouseButtonState.Pressed||Mouse.RightButton==MouseButtonState.Pressed||Mouse.MiddleButton==MouseButtonState.Pressed)ReleaseInput();};
            image.IsVisibleChanged+=(_,_)=>{if(!image.IsVisible)ReleaseInput();};
            image.PreviewMouseDown+=(_,e)=>{
                if(BeginPull(e) || !activeInput)return;
                image.Focus();
                if(!pointerOn)return;
                int op=e.ChangedButton switch{MouseButton.Left=>2,MouseButton.Right=>4,MouseButton.Middle=>6,_=>0};
                if(op==0 || !Pointer(op,e))return;
                image.CaptureMouse();e.Handled=true;
            };
            image.PreviewMouseUp+=(_,e)=>{
                if(EndPull(e) || !pointerOn || !image.IsMouseCaptured)return;
                int op=e.ChangedButton switch{MouseButton.Left=>3,MouseButton.Right=>5,MouseButton.Middle=>7,_=>0};
                if(op!=0 && !Pointer(op,e))ReleaseInput();
                if(e.LeftButton==MouseButtonState.Released && e.RightButton==MouseButtonState.Released && e.MiddleButton==MouseButtonState.Released)
                    image.ReleaseMouseCapture();
                e.Handled=true;
            };
            image.PreviewMouseMove+=(_,e)=>{
                if(pull!=null || !pointerOn || !image.IsKeyboardFocused || Environment.TickCount64-lastMove<32 || pendingCommands>2)return;
                lastMove=Environment.TickCount64;Pointer(1,e);
            };
            image.PreviewMouseWheel+=(_,e)=>{if(pointerOn && image.IsKeyboardFocused)e.Handled=Pointer(8,e,e.Delta);};
            image.PreviewKeyDown+=(_,e)=>KeyEvent(e,true);
            image.PreviewKeyUp+=(_,e)=>KeyEvent(e,false);
        }
        void KeyEvent(KeyEventArgs e,bool down)
        {
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            if(key==Key.Escape && pull!=null){ReleaseInput();e.Handled=true;return;}
            if(key==Key.Escape && activeInput){
                ReleaseInput();pointer.IsChecked=keyboard.IsChecked=false;e.Handled=true;return;
            }
            if(key==Key.V && blockPaste){if(!down)blockPaste=false;e.Handled=true;return;}
            if(pull!=null || !keysOn || !image.IsKeyboardFocused)return;
            if(down && key==Key.V && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) &&
                shareClip.IsChecked==true && (clipboard==null || clipboard.Pending))
            {
                blockPaste=true;e.Handled=true;
                clipInfo.Text="Aguarde a cópia e pressione Ctrl+V novamente.";
                return;
            }
            int code=KeyInterop.VirtualKeyFromKey(key);
            if(code is <8 or >=255)return;
            remoteFocus=true;Command([(byte)(down?9:10),(byte)code]);e.Handled=true;
        }
        internal static byte[]? MapPointer(int op,Point point,Size area,int width,int height,int delta)
        {
            double scale=Math.Min(area.Width/width,area.Height/height);
            if(scale<=0||!double.IsFinite(scale))return null;
            double w=width*scale,h=height*scale;
            double x=(point.X-(area.Width-w)/2)/w,y=(point.Y-(area.Height-h)/2)/h;
            if(x<0||x>1||y<0||y>1)return null;
            byte[] bytes=new byte[op==8?7:5];
            bytes[0]=(byte)op;
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(1),(ushort)Math.Round(x*65535));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(3),(ushort)Math.Round(y*65535));
            if(op==8)BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(5),(short)Math.Clamp(delta,-1200,1200));
            return bytes;
        }
        bool Pointer(int op,MouseEventArgs e,int delta=0)
        {
            if(image.Source is not BitmapSource frame || !image.IsKeyboardFocused)return false;
            var data=MapPointer(op,e.GetPosition(image),image.RenderSize,frame.PixelWidth,frame.PixelHeight,delta);
            if(data==null)return false;
            remoteFocus=true;Command(data);return true;
        }
        void Offer(RemoteRights rights)
        {
            if(offered==rights)return;
            var previous=offered;
            offered=rights;
            remoteTools.Visibility=rights==0?Visibility.Collapsed:Visibility.Visible;
            foreach(var (box,flag) in new[]{(pointer,RemoteRights.Mouse),(keyboard,RemoteRights.Keyboard),(listen,RemoteRights.Audio),(shareClip,RemoteRights.Clipboard),(dragFiles,RemoteRights.Drag)}){
                bool visible=rights.HasFlag(flag);
                box.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
                if(!visible)box.IsChecked=false;
            }
            image.AllowDrop=rights.HasFlag(RemoteRights.Drag) && link?.Internet==true;
            if(!image.AllowDrop){pending=null;AbortPull();}
            UpdateMode();
            if(previous.HasFlag(RemoteRights.Audio)&&!rights.HasFlag(RemoteRights.Audio))
                state.Text+=" · Áudio indisponível na origem";
        }
        async Task ReceiveClipboard(PcLink current,byte[] data)
        {
            if(data.Length>0 && data[0]==6){
                if(pending!=null)_=win.Dispatcher.InvokeAsync(()=>DropReply(current,data));
                return;
            }
            if(shareClip.IsChecked!=true || !offered.HasFlag(RemoteRights.Clipboard) || image.Source==null)return;
            if(data.Length==1 && data[0] is 4 or 5)
            {
                if(data[0]==4)
                    clipboard??=RemoteClipboard.Start(current,false,()=>link==current && shareClip.IsChecked==true,
                        text=>clipInfo.Text=text,()=>Stop("A conexão foi interrompida."));
                if(clipboard==null || data[0]==5)
                {
                    shareClip.IsChecked=false;
                    clipInfo.Text="Área de transferência em uso em outra sessão.";
                    return;
                }
                clipInfo.Text="Ctrl+C e Ctrl+V · Inclui pastas e itens ocultos. Evite copiar senhas.";
                return;
            }
            if(clipboard!=null)await clipboard.Receive(data);
        }
        void PlaySound(string value)
        {
            if(output==null || !offered.HasFlag(RemoteRights.Audio))return;
            try{output.Play(Convert.FromBase64String(value));}
            catch(Exception){listen.IsChecked=false;state.Text="Não foi possível tocar o áudio neste PC.";}
        }
    }
}
