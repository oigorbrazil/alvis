using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Display = System.Windows.Forms.Screen;

namespace Alvis.Native;

internal sealed record ScreenUpdate(bool Enhanced,bool Patch,int X,int Y,int W,int H,byte[] Pixels,int Bytes,int Monitor=1,int Count=1,RemoteRights Rights=0)
{
    public static ScreenUpdate Decode(string encoded)
    {
        byte[] bytes=Convert.FromBase64String(encoded);
        bool patch=bytes.AsSpan().StartsWith("ALV2"u8);
        if(patch && bytes.Length==4)return new(true,true,0,0,0,0,[],4);
        bool tagged=!patch && bytes.AsSpan().EndsWith("ALV2"u8);
        bool multi=!patch && bytes.Length>6 && bytes.AsSpan().EndsWith("ALVM"u8);
        int start=patch?8:0,length=bytes.Length-start-(multi?6:tagged?4:0);
        RemoteRights rights=0;
        if((multi||tagged) && length>7 && bytes.AsSpan(length-5,4).SequenceEqual("ALVR"u8)){
            rights=(RemoteRights)(bytes[length-1]&31);length-=5;
        }
        if(length<4 || bytes[start]!=255 || bytes[start+1]!=216)throw new IOException("Imagem inválida.");
        int x=patch?BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4)):0;
        int y=patch?BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(6)):0;
        using var data=new MemoryStream(bytes,start,length,false);
        var frame=new JpegBitmapDecoder(data,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
        int w=frame.PixelWidth,h=frame.PixelHeight;
        if(w<1 || h<1 || w>2560-x || h>1600-y)throw new IOException("Tamanho de imagem inválido.");
        var pixels=new byte[w*h*4];
        new FormatConvertedBitmap(frame,PixelFormats.Bgr32,null,0).CopyPixels(pixels,w*4,0);
        return new(patch||tagged||multi,patch,x,y,w,h,pixels,bytes.Length,multi?bytes[^6]:1,multi?bytes[^5]:1,rights);
    }

    public WriteableBitmap Apply(WriteableBitmap? canvas)
    {
        if(Patch)
        {
            if(canvas==null || X+W>canvas.PixelWidth || Y+H>canvas.PixelHeight)
                throw new IOException("Região fora da tela.");
        }
        else if(canvas==null || W!=canvas.PixelWidth || H!=canvas.PixelHeight)
            canvas=new WriteableBitmap(W,H,96,96,PixelFormats.Bgr32,null);
        if(W>0)canvas.WritePixels(new Int32Rect(X,Y,W,H),Pixels,W*4,0);
        return canvas;
    }
}

public partial class MainWindow
{
    static FrameworkElement DisplayChoices(Display selected,Action<Display> change)
    {
        var screens=Display.AllScreens;
        if(screens.Length<2)return new Border();
        var choice=new ComboBox{MinWidth=116,Margin=new Thickness(12,0,0,0),ToolTip="Trocar a tela compartilhada nesta sessão"};
        AutomationProperties.SetName(choice,"Monitor em transmissão");
        foreach(var s in screens)
        {
            var item=new ComboBoxItem{Content=$"Monitor {choice.Items.Count+1}",Tag=s,ToolTip=$"{s.Bounds.Width} × {s.Bounds.Height}"};
            choice.Items.Add(item);
            if(s.DeviceName==selected.DeviceName)choice.SelectedItem=item;
        }
        choice.SelectionChanged+=(_,_)=>{
            if(choice.SelectedItem is ComboBoxItem{Tag:Display next})change(next);
        };
        return choice;
    }

    sealed partial class SharePage
    {
        readonly ScrollViewer viewport=new(){Background=Brushes.Black,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            VerticalContentAlignment=VerticalAlignment.Stretch,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
        readonly Stopwatch sample=new();
        int frames,bytes;
        ComboBox quality=null!,speed=null!,zoom=null!;
        Button refresh=null!,nextMonitor=null!;
        Window? full;
        bool requestFull,cycle;
        UIElement Viewer()
        {
            var tools=new WrapPanel{Margin=new Thickness(0,0,0,6)};
            void Add(FrameworkElement element)
            {
                element.Margin=new Thickness(0,0,6,6);
                element.MinHeight=34;
                tools.Children.Add(element);
            }
            ComboBox Menu(string name,int width,params string[] items)
            {
                var menu=new ComboBox{ItemsSource=items,SelectedIndex=0,MinWidth=width,ToolTip=name};
                AutomationProperties.SetName(menu,name);
                Add(menu);
                return menu;
            }
            nextMonitor=Action("Próximo monitor",()=>cycle=true);
            nextMonitor.Visibility=Visibility.Collapsed;
            nextMonitor.ToolTip="Ver o próximo monitor do PC de origem";
            Add(nextMonitor);
            quality=Menu("Qualidade da transmissão",142,"Automática","Econômica","Equilibrada","Alta definição");
            speed=Menu("Limite de quadros por segundo",115,"FPS auto","Até 5 FPS","Até 15 FPS","Até 30 FPS");
            zoom=Menu("Escala da tela",106,"Ajustar","100%","150%","200%");
            zoom.SelectionChanged+=(_,_)=>ScaleImage();
            refresh=Action("Atualizar imagem",()=>requestFull=true);
            Add(refresh);
            Add(Action("Salvar PNG",SaveFrame));
            Add(Action("Tela cheia",FullScreen));
            viewport.Content=image;
            BindRemote();
            image.MouseLeftButtonDown+=(_,e)=>{if(!activeInput && e.ClickCount==2)FullScreen();};
            DockPanel.SetDock(tools,Dock.Top);
            DockPanel.SetDock(remoteTools,Dock.Top);
            return new DockPanel{Children={tools,remoteTools,viewport}};
        }

        void ScaleImage()
        {
            if(image.Source is not BitmapSource frame)return;
            double factor=zoom.SelectedIndex switch{1=>1,2=>1.5,3=>2,_=>0};
            var dpi=VisualTreeHelper.GetDpi(image);
            double scale=full==null?NativeTheme.Scale:1;
            image.Width=factor==0?double.NaN:frame.PixelWidth*factor/dpi.DpiScaleX/scale;
            image.Height=factor==0?double.NaN:frame.PixelHeight*factor/dpi.DpiScaleY/scale;
            viewport.HorizontalScrollBarVisibility=viewport.VerticalScrollBarVisibility=
                factor==0?ScrollBarVisibility.Disabled:ScrollBarVisibility.Auto;
        }

        void FullScreen()
        {
            if(full!=null){full.Close();return;}
            if(image.Source==null)return;
            var parent=(DockPanel)viewport.Parent;
            parent.Children.Remove(viewport);
            var exit=Action("Sair da tela cheia  ·  Esc",FullScreen);
            exit.HorizontalAlignment=HorizontalAlignment.Right;
            exit.VerticalAlignment=VerticalAlignment.Top;
            exit.Margin=new Thickness(14);
            exit.Opacity=.82;
            var layer=new Grid{Children={viewport,exit}};
            var window=full=new Window{Owner=win,Title="Alvis · "+state.Text,WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,Background=Brushes.Black,Content=layer,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            window.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){ReleaseInput();pointer.IsChecked=keyboard.IsChecked=false;e.Handled=true;window.Close();}};
            window.Closed+=(_,_)=>{
                layer.Children.Remove(viewport);
                full=null;
                parent.Children.Add(viewport);
                ScaleImage();
            };
            window.Deactivated+=(_,_)=>ReleaseInput();
            window.Show();
            window.WindowState=WindowState.Maximized;
            ScaleImage();
            if(activeInput)image.Focus();
        }

        void SaveFrame()
        {
            if(image.Source is not BitmapSource frame)return;
            var copy=frame.Clone();
            var dialog=new SaveFileDialog{Filter="Imagem PNG|*.png",FileName=$"Alvis-{DateTime.Now:yyyyMMdd-HHmmss}.png"};
            if(dialog.ShowDialog(win)!=true)return;
            try
            {
                using var file=dialog.OpenFile();
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(copy));
                encoder.Save(file);
            }
            catch(Exception e)when(e is IOException or UnauthorizedAccessException)
            {InApp.Show(win,e.Message,"Erro ao salvar imagem");}
        }

        string Render(ScreenUpdate update)
        {
            var canvas=update.Apply(image.Source as WriteableBitmap);
            if(image.Source!=canvas){image.Source=canvas;ScaleImage();}
            quality.IsEnabled=speed.IsEnabled=refresh.IsEnabled=update.Enhanced;
            if(!update.Patch)
            {
                if(link?.Internet==true)Offer(update.Rights);
                nextMonitor.Visibility=update.Count>1?Visibility.Visible:Visibility.Collapsed;
                nextMonitor.Content=$"Monitor {update.Monitor}/{update.Count}  →";
            }
            bytes+=update.Bytes;
            if(update.W>0)frames++;
            if(!sample.IsRunning || sample.ElapsedMilliseconds>=1000)
            {
                var elapsed=sample.Elapsed.TotalSeconds;
                detail.Text=$"{canvas.PixelWidth} × {canvas.PixelHeight}"+
                    (elapsed>0?$"   ·   {frames/elapsed:0.#} FPS   ·   {bytes/1024/elapsed:0.#} KiB/s":"")+
                    (update.Enhanced?"":"   ·   Atualize o Alvis na origem para ajustar a qualidade");
                sample.Restart();
                frames=bytes=0;
            }
            int prefs=128 | quality.SelectedIndex | (speed.SelectedIndex<<2) | (requestFull?16:0) | (cycle?32:0);
            requestFull=cycle=false;
            return update.Enhanced?"next "+prefs:"next";
        }

        void ResetViewer()
        {
            ReleaseInput();Offer(0);
            full?.Close();
            image.Source=null;
            requestFull=cycle=false;
            frames=bytes=0;
            sample.Reset();
        }
    }
}
