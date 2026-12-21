using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Alvis.Native;
// A file of this computer goes to another one that is online, or becomes a task of an agent.
public partial class MainWindow
{
    Task ChooseShare(string request,bool folder=false)
    {
        if(folder){
            var pick=new OpenFolderDialog{Title="Compartilhar pasta"};
            return pick.ShowDialog(this)==true?ShareSelection([pick.FolderName],request):Task.CompletedTask;
        }
        var files=new OpenFileDialog{Title="Compartilhar arquivos",Multiselect=true};
        return files.ShowDialog(this)==true?ShareSelection(files.FileNames,request):Task.CompletedTask;
    }

    async Task ShareSelection(string[] paths,string request="")
    {
        if(paths.Length==0)return;
        var pcs=computers.Where(pc=>True(pc,"online")).ToList();
        var destinations=pcs.ToDictionary(pc=>"pc/"+S(pc,"id"),pc=>S(pc,"name")+" · "+S(pc,"email")+" · "+S(pc,"id")[..8]);
        destinations["agent"]="Agente · Preparar tarefa";
        string choice="";
        await Form("Compartilhar",[new("to","Destino",destinations.Keys.First(),destinations.Keys.ToArray(),Name:k=>destinations[k])],v=>{
            choice=(string)v["to"];return Task.CompletedTask;
        },"Continuar",string.Join("\n",paths)+"\n\n"+(pcs.Count>0?"O outro computador precisa autorizar a transferência.":"Nenhum outro computador está online agora."),400);
        if(choice=="")return;
        if(choice=="agent"){await PrepareFileTask(paths,request);return;}
        bool accepted=false;
        await Form("Confirmar envio",[],_=>{accepted=true;return Task.CompletedTask;},"Enviar",
            destinations[choice]+"\n"+string.Join("\n",paths)+"\n\nCópia direta para a pasta autorizada no computador online."+
            (paths.Any(Directory.Exists)?" A pasta inclui subpastas e itens ocultos.":""),400);
        if(!accepted)return;
        var selection=DropLocation.LocalSelection(paths);
        var pc=pcs.Single(x=>"pc/"+S(x,"id")==choice);
        await Navigate("Computadores");
        if(route!="Computadores"||!computers.Any(x=>S(x,"id")==S(pc,"id")&&S(x,"scope")==S(pc,"scope")&&S(x,"peer")==S(pc,"peer")&&True(x,"online")))
            throw new IOException("Confira o computador e tente novamente.");
        OpenPcTab(pc,"transfer",false).Files!.FromScreen(S(pc,"id"),new(true,selection.Parent,"",selection.Names),msg=>status.Text=msg);
    }
}
