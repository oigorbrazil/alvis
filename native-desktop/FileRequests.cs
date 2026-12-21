using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Alvis.Native;
public partial class MainWindow
{
    static string FileWords(string value)=>Regex.Replace(string.Concat(value.Normalize(NormalizationForm.FormD)
        .Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)).ToLowerInvariant(),@"[^a-z0-9]+"," ").Trim();
    static bool Mentions(string request,string name)=>FileWords(name)!=""&&(" "+FileWords(request)+" ").Contains(" "+FileWords(name)+" ");
    void CheckFileTask()
    {
        if(taskFiles.Count>0||taskDraft.Trim()!="")throw new IOException("Conclua ou limpe o rascunho em Tarefas antes de preparar outro.");
    }
    async Task PrepareFileTask(string[] paths,string request)
    {
        CheckFileTask();CheckFiles(paths,0);
        await Navigate("Tarefas");
        if(route!="Tarefas")return;
        CheckFileTask();
        var matches=TaskTeam.Where(a=>Mentions(request,S(a,"name"))).ToList();
        if(matches.Count==1)ChooseTaskAgent(matches[0]);
        taskEdits=false;
        taskDraft=request==""?"":request;
        AddTaskFiles(paths);
        taskInput?.Focus();
    }

    // Only user-entered requests open a review. A model response never dispatches a file.
    static bool SendsFile(string text,bool attached)
    {
        var q=FileWords(text);
        if(Regex.IsMatch(q,@"^(alvis )?(por favor )?(envie|enviar|manda|mande|mandar|compartilhe|compartilhar)\b")
          &&Regex.IsMatch(q,@"\b(para|pra|pro|com)\b")&&
          (attached||Regex.IsMatch(q,@"\b(arquivo|arquivos|documento|pdf|relatorio|planilha|imagem|pasta|anexo|zip|txt|csv|png|xlsx|docx)\b")))return true;
        return false;
    }

    async Task<bool> FileRequest(string text,List<JsonNode> attachments)
    {
        if(!SendsFile(text,attachments.Count>0))return false;
        if(attachments.Count>0){
            var paths=attachments.Select(a=>S(a,"localSource")).ToArray();
            if(paths.Any(p=>!File.Exists(p)))throw new IOException("Escolha o arquivo novamente na Biblioteca.");
            await ShareSelection(paths,request:text);
            return true;
        }
        if(Mentions(text,"pasta")){await ChooseShare(text,true);return true;}
        var items=Rows(await Workspace("files"),"files").Select(x=>S(x,"path")).Where(File.Exists).Distinct().ToArray();
        if(items.Length==0){await ChooseShare(text);return true;}
        var sorted=items.OrderByDescending(p=>FileWords(text).Split(' ').Count(w=>w.Length>=3&&Mentions(Path.GetFileName(p),w)))
            .ThenByDescending(File.GetLastWriteTimeUtc).Take(60).ToArray();
        string? chosen=null;
        await Form("Escolher arquivo",[new("file","Sugestões da Biblioteca",sorted[0],[..sorted,""],Name:p=>p==""?"Procurar no computador…":p)],
            v=>{chosen=(string)v["file"];return Task.CompletedTask;},"Continuar","Confira a sugestão antes de escolher o destino.",340);
        if(chosen=="")await ChooseShare(text);
        else if(chosen!=null)await ShareSelection([chosen],request:text);
        return true;
    }
}
