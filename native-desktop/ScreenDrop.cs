using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Alvis.Native;

public partial class MainWindow
{
    sealed record DropJob(bool Upload,string Local,string Remote,string[] Names);

    sealed partial class TransferPage
    {
        DropJob? waitingDrop;
        Action<string>? dropReport;
        bool ownDrop;
        internal bool Dropping=>dropReport!=null;
        internal void FromScreen(string id,DropJob job,Action<string> report)
        {
            if(busy || waitingDrop!=null || link!=null && (!connected || peer!=id))
                throw new IOException("Conclua a transferência atual antes de arrastar.");
            if(link!=null){dropReport=report;BeginDrop(job);return;}
            var pc=app.computers.Single(c=>S(c,"id")==id);
            var channel=app.InternetLink(pc);
            peer=id;ownDrop=true;waitingDrop=job;dropReport=report;
            computers.SelectedItem=computers.Items.Cast<ComboBoxItem>().FirstOrDefault(i=>S(i.Tag as System.Text.Json.Nodes.JsonNode,"id")==id);
            Start(channel);
        }
        internal void CancelDrop(string id)
        {
            if(peer==id && dropReport!=null)Stop("Cópia interrompida. Itens concluídos foram mantidos.");
        }
        void BeginDrop(DropJob job)
        {
            waitingDrop=null;
            copying=busy=true;meter.Value=0;meter.IsIndeterminate=true;Update();
            Notice(job.Upload?"Enviando…":"Recebendo…");
            Submit(new{action=job.Upload?"send":"receive",remote=job.Remote,local=job.Local,names=job.Names});
        }
    }

    sealed partial class SharePage
    {
        readonly CheckBox dragFiles=new(){Content="Arrastar da tela",ToolTip="Selecione os itens no Explorador remoto. Ative esta opção e arraste da janela remota para o Explorador local."};
        readonly TextBlock dragInfo=OneLine(Muted("",12));
        Button cancelDrag=null!;
        byte[]? pull;
        int token;
        DropJob? pending;
        bool canDrop=>link?.Internet==true && offered.HasFlag(RemoteRights.Drag);
        void ReportDrop(string text)
        {
            dragInfo.Text=text;dragInfo.ToolTip=text;
            if(full!=null)full.Title="Alvis · "+text;
        }
        byte[]? At(byte op,Point p)
        {
            if(!canDrop || image.Source is not BitmapSource frame)return null;
            var pos=MapPointer(op,p,image.RenderSize,frame.PixelWidth,frame.PixelHeight,0);
            if(pos==null)return null;
            var data=new byte[9];pos.CopyTo(data,0);
            return data;
        }
        void BindDrop()
        {
            cancelDrag=Action("Cancelar cópia",()=>files?.CancelDrop(connectedId));
            cancelDrag.Visibility=Visibility.Collapsed;
            dragInfo.MaxWidth=600;
            remoteTools.Children.Add(cancelDrag);remoteTools.Children.Add(dragInfo);
            dragFiles.Checked+=(_,_)=>{ReleaseInput();ReportDrop("Arraste a seleção do Explorador remoto até uma janela do Explorador local.");};
            dragFiles.Unchecked+=(_,_)=>{AbortPull();if(cancelDrag.Visibility!=Visibility.Visible)ReportDrop("");};
            image.LostMouseCapture+=(_,_)=>AbortPull();
            image.DragOver+=(_,e)=>{
                bool valid=e.Data.GetDataPresent(DataFormats.FileDrop,false) && e.AllowedEffects.HasFlag(DragDropEffects.Copy);
                e.Effects=valid && At(15,e.GetPosition(image))!=null?DragDropEffects.Copy:DragDropEffects.None;
                if(valid && canDrop && pending==null && cancelDrag.Visibility!=Visibility.Visible)
                    ReportDrop("Solte sobre a janela da pasta remota. Confira o destino antes de copiar.");
                e.Handled=true;
            };
            image.DragLeave+=(_,_)=>{if(pending==null && cancelDrag.Visibility!=Visibility.Visible)ReportDrop("");};
            image.Drop+=(_,e)=>{
                e.Handled=true;e.Effects=DragDropEffects.None;
                try{
                    if(At(15,e.GetPosition(image)) is not {} data || !e.AllowedEffects.HasFlag(DragDropEffects.Copy)
                        || e.Data.GetData(DataFormats.FileDrop,false) is not string[] paths)return;
                    var selected=DropLocation.LocalSelection(paths);
                    AskDrop(data,new(true,selected.Parent,"",selected.Names));
                    e.Effects=DragDropEffects.Copy;
                }catch(Exception ex){ReportDrop(ex.Message);}
            };
        }
        void AbortPull()
        {
            if(pull==null)return;
            pull=null;image.Cursor=null;
            if(image.IsMouseCaptured)image.ReleaseMouseCapture();
        }
        bool BeginPull(MouseButtonEventArgs e)
        {
            if(dragFiles.IsChecked!=true || e.ChangedButton!=MouseButton.Left)return false;
            e.Handled=true;
            if(At(16,e.GetPosition(image)) is {} request){
                image.Focus();
                if(image.CaptureMouse()){pull=request;image.Cursor=Cursors.Hand;}
            }
            return true;
        }
        bool EndPull(MouseButtonEventArgs e)
        {
            if(pull is not {} request)return false;
            e.Handled=true;
            var point=image.PointToScreen(e.GetPosition(image));
            AbortPull();dragFiles.IsChecked=false;
            try{
                var folder=DropLocation.Explorer(new((int)point.X,(int)point.Y),false);
                AskDrop(request,new(false,folder.Parent,"",[]));
            }catch(Exception ex){ReportDrop(ex.Message);}
            return true;
        }
        async void AskDrop(byte[] data,DropJob job)
        {
            if(!canDrop || pending!=null || cancelDrag.Visibility==Visibility.Visible)return;
            pending=job;
            int id=++token;
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(5),id);
            ReportDrop("Conferindo pasta…");Command(data);
            await Task.Delay(12000);
            if(id==token && pending!=null){pending=null;ReportDrop("Sem resposta. Confira as permissões e versões dos dois PCs.");}
        }
        void DropReply(PcLink current,byte[] data)
        {
            if(!canDrop || current!=link || pending is not {} job || data.Length<5 ||
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(1))!=token)return;
            pending=null;
            try{
                if(data.Length==5)throw new IOException("Selecione itens da pasta autorizada no Explorador remoto com uma única aba.");
                var reply=JsonSerializer.Deserialize<DropLocation.Reply>(data.AsSpan(5))!;
                string[] names=job.Upload?job.Names:reply.Names;
                if(names.Length==0 || names.Any(n=>string.IsNullOrEmpty(n)||n is "." or ".." || n.IndexOfAny(Path.GetInvalidFileNameChars())>=0))
                    throw new IOException("Seleção inválida.");
                string other=reply.Root+(reply.Folder==""?"":" / "+reply.Folder);
                string target=job.Upload?"outro PC · "+other:"este PC · "+job.Local;
                string warning=reply.Fallback?"Não reconheci uma pasta autorizada nesse ponto. Usar a raiz compartilhada?\n\n":"";
                string summary=string.Join("\n",names.Take(5))+(names.Length>5?$"\n+ {names.Length-5} itens":"");
                if(InApp.Show(full??win,warning+$"Copiar para {target}?\n\n{summary}\n\nPastas incluem itens ocultos. Nomes repetidos serão ignorados.",
                    "Copiar entre computadores",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)
                {ReportDrop("Cópia cancelada.");return;}
                if(current!=link || !canDrop || files==null || BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(1))!=token)return;
                full?.Close();
                cancelDrag.Visibility=Visibility.Visible;
                files.FromScreen(connectedId,job with{Remote=reply.Folder,Names=names},text=>{
                    ReportDrop(text);
                    if(files?.Dropping!=true)cancelDrag.Visibility=Visibility.Collapsed;
                });
            }catch(Exception ex){cancelDrag.Visibility=Visibility.Collapsed;ReportDrop(ex.Message);}
        }
    }
}
