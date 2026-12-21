package app.opusagent.mobile;

import static app.opusagent.mobile.Main.*;
import android.app.*;
import android.view.*;
import android.widget.*;
import android.text.InputFilter;
import org.json.*;
import java.util.*;
import java.util.function.Consumer;

/** Project panels use the same scoped connection and request generation as the chat. */
final class ProjectTools {
    final Main m;
    String path="", search="", failure="";
    int page;
    JSONObject result;
    ProjectTools(Main main){m=main;}
    void reset(){path=search=failure="";page=0;result=null;}
    void read(JSONObject req,Consumer<JSONObject> done){
        if(m.pc==null||m.sending)return;
        failure="";
        m.generation++;m.polling=false;
        Link link=m.pc;m.scoped(req);
        m.request(()->link.call(req),false,done);
    }
    boolean allowed(){return m.catalog.optBoolean(m.tab.equals(NOTES)?"notes":"manage");}
    void load(){
        if(!allowed()||m.sending)return;
        result=null;failure="";m.render();
        JSONObject req;
        if(m.tab.equals(FILES))req=obj("action","files","path",path,"query",search);
        else if(m.tab.equals(NOTES)){req=obj("action","notes","op","list","query",search);set(req,"page",page);}
        else req=obj("action","routines","op","list");
        read(req,r->{result=r;m.render();});
    }
    void failed(String reason){if(result!=null){m.notifyUser(reason);return;}failure=reason;m.render();}
    void show(){
        if(m.pc==null){m.shortcut("pc","Conectar ao computador","",()->m.go(PCS));return;}
        if(!allowed()){
            m.heading("Permissão necessária");
            m.add(m.main,m.muted("No PC, abra Configurações → Conta → Permissões ao lado deste celular. Marque “"+
                (m.tab.equals(NOTES)?"Second Brain":"Gerenciar projetos")+"”. Salve e atualize a sessão."));
            m.gap(m.main,15);m.shortcut("pc","Ver sessão","",()->m.go(PCS));return;
        }
        if(!failure.isEmpty()){m.add(m.main,m.muted(failure));m.gap(m.main,12);m.add(m.main,m.chip("Tentar de novo",false,this::load));return;}
        if(result==null){m.add(m.main,m.muted("Consultando o computador…"));return;}
        if(m.tab.equals(FILES))files();
        else if(m.tab.equals(NOTES))notes();
        else routines();
    }
    void document(String title,String body){
        MobileShell.Sheet sheet=m.shell.new Sheet(title,"");
        TextView t=m.add(sheet.options,m.label(body,15,WHITE,m.normal));
        t.setTextIsSelectable(true);t.setLineSpacing(m.dp(4),1);
        sheet.show();
    }
    void showContext(String agent){
        read(obj("action","context","agent",agent),r->document("Contexto compartilhado",val(r,"markdown")));
    }
    void searchBox(String label){
        LinearLayout line=m.add(m.main,m.row());
        TextView searchView=m.flex(line,m.one(m.muted(search.isEmpty()?label:search)));
        m.pad(searchView,13,13);searchView.setBackground(m.bg(PANEL,10,LINE));
        m.tap(searchView,label,()->m.ask(label,search,q->{search=q;page=0;load();}));
        m.btn(line,search.isEmpty()?"search":"close",search.isEmpty()?label:"Limpar",()->{
            if(search.isEmpty())searchView.performClick();else {search="";page=0;load();}
        });m.gap(m.main,10);
    }
    boolean up(){
        if(path.isEmpty())return false;
        int split=path.lastIndexOf('/');
        path=split<0?"":path.substring(0,split);search="";load();return true;
    }
    void files(){
        m.shortcut("stack","Alterações Git","Ver arquivos modificados e diferenças",()->read(obj("action","review"),r->{
            String text=val(r,"status")+"\n"+val(r,"diff");
            document("Alterações no projeto",text.trim().isEmpty()?"Sem alterações locais.":text+(r.optBoolean("truncated")?"\n… prévia parcial":""));
        }));
        if(!path.isEmpty())m.shortcut("back",path,"Voltar uma pasta",this::up);
        searchBox("Buscar nesta pasta");
        List<JSONObject> entries=list(result.optJSONArray("entries"));
        for(JSONObject file:entries){
            String name=val(file,"name"), target=path.isEmpty()?name:path+"/"+name;
            boolean dir=file.optBoolean("dir");
            m.shortcut(dir?"folder":"book",name,"",()->{
                if(dir){path=target;search="";load();}
                else read(obj("action","files","path",target),r->document(name,val(r,"text")));
            });
        }
        if(entries.isEmpty())m.add(m.main,m.muted("Nenhum arquivo visível."));
        else if(entries.size()<result.optInt("total"))m.add(m.main,m.muted("Mostrando os primeiros 250 itens. Use a busca para filtrar."));
    }
    void notes(){
        m.shortcut("plus","Nova nota","Salvar em 00-Inbox",()->editNote(null));
        searchBox("Buscar notas do Second Brain");
        List<JSONObject> entries=list(result.optJSONArray("entries"));
        for(JSONObject entry:entries){
            String id=val(entry,"id");
            m.shortcut("book",val(entry,"title"),val(entry,"group"),()->read(obj("action","notes","op","read","id",id),this::editNote));
        }
        if(entries.isEmpty())m.add(m.main,m.muted("Nenhuma nota encontrada."));
        LinearLayout nav=m.add(m.main,m.row());
        if(page>0)m.add(nav,m.chip("Anterior",false,()->{page--;load();}));
        m.flex(nav,new Space(m));
        if((page+1)*result.optInt("pageSize")<result.optInt("total"))m.add(nav,m.chip("Próxima",false,()->{page++;load();}));
    }
    EditText field(LinearLayout box,String hint,String content,int lines,int limit){
        m.add(box,m.label(hint,13,MUTED,m.medium));m.gap(box,5);
        EditText e=m.add(box,m.sheetInput(hint));e.setText(content);e.setMaxLines(lines);
        if(lines==1)e.setSingleLine();else e.setMinLines(Math.min(lines,4));
        e.setFilters(new InputFilter[]{new InputFilter.LengthFilter(limit)});
        e.setGravity(Gravity.TOP|Gravity.START);m.gap(box,12);
        return e;
    }
    void formDialog(String title,LinearLayout box,Consumer<Dialog> save){
        MobileShell.Sheet sheet=m.shell.new Sheet(title,"");
        m.add(sheet.options,box);
        sheet.buttons("Cancelar","Salvar",()->{if(!m.sending)save.accept(sheet.dialog);});
        sheet.show();
    }
    void editNote(JSONObject note){
        boolean create=note==null;
        if(!create&&val(note,"text").length()>40000){document(val(note,"title"),val(note,"text"));return;}
        LinearLayout box=m.col();
        EditText title=create?field(box,"Título","",1,180):null;
        EditText body=field(box,"Conteúdo em Markdown",val(note,"text"),16,40000);
        formDialog(create?"Nova nota":val(note,"title"),box,d->{
            if((create&&blank(title))||blank(body)){m.notifyUser("Preencha o título e a nota.");return;}
            JSONObject req=obj("action","notes","op",create?"record":"update","text",body.getText().toString());
            if(create)set(req,"title",title.getText().toString());
            else {set(req,"id",val(note,"id"));set(req,"revision",val(note,"revision"));}
            m.sendRequest(req,r->{d.dismiss();m.notifyUser("Nota salva.");load();});
        });
    }
    boolean blank(EditText field){return field.getText().toString().trim().isEmpty();}
    void editAgent(JSONObject a){
        boolean create=val(a,"id").isEmpty();
        LinearLayout box=m.col();
        EditText title=field(box,"Nome",val(a,"name"),1,80);
        String[] provider={create?"codex":val(a,"provider")},model={val(a,"model")};
        TextView pick=m.add(box,m.chip("Modelo",false,()->{}));
        Runnable refresh=()->pick.setText(providerName(provider[0])+" · "+(model[0].isEmpty()?"Padrão":model[0])+"  ▾");
        refresh.run();m.gap(box,12);
        pick.setOnClickListener(v->{
            List<String> names=new ArrayList<>(),codes=new ArrayList<>(),models=new ArrayList<>();
            for(String p:new String[]{"codex","claude"}){
                if(!create&&!provider[0].equals(p))continue;
                names.add(providerName(p)+" · padrão");codes.add(p);models.add("");
                for(JSONObject ai:m.rows("ais"))if(val(ai,"provider").equals(p))
                    for(JSONObject entry:list(ai.optJSONArray("models"))){
                        names.add(providerName(p)+" · "+val(entry,"name"));codes.add(p);models.add(val(entry,"id"));
                    }
            }
            int current=-1;
            for(int i=0;i<names.size();i++)
                if(provider[0].equals(codes.get(i))&&model[0].equals(models.get(i)))current=i;
            m.shell.choices("Modelo do agente",names.toArray(new String[0]),current,i->{
                provider[0]=codes.get(i);model[0]=models.get(i);refresh.run();
            });
        });
        EditText system=field(box,"Instruções",val(a,"instructions"),8,7000);
        formDialog(create?"Novo agente":"Configurar agente",box,d->{
            if(blank(title)){title.setError("Informe o nome.");return;}
            JSONObject req=obj("action","agent-save","agent",val(a,"id"),"provider",provider[0],"model",model[0],
                "name",title.getText().toString(),"instructions",system.getText().toString());
            if(!create)set(req,"revision",a.optInt("revision"));
            m.sendRequest(req,r->{d.dismiss();m.notifyUser("Agente salvo.");m.go(AGENTS);});
        });
    }
    void routines(){
        m.shortcut("plus","Nova automação","Executar um pedido em horários definidos",this::schedule);
        m.add(m.main,m.muted("Rotinas de leitura dos agentes deste projeto. Horário do computador."));
        m.gap(m.main,16);
        List<JSONObject> rows=list(result.optJSONArray("entries"));
        for(JSONObject row:rows){
            boolean active=row.optBoolean("enabled");
            String agent=val(m.find("agents",val(row,"profile")),"name");
            String sub=agent+" · "+(active?val(row,"schedule"):"Pausada");
            m.shortcut(active?"clock":"pause",val(row,"name"),sub,()->{
                String message=agent+"  ·  "+val(row,"schedule")+"\n\n"+val(row,"prompt");
                if(active)message+="\n\nPróxima execução em "+val(row,"next_run").replace("T"," ");
                m.shell.confirm(val(row,"name"),message,"Fechar",active?"Pausar":"Retomar",()->
                    m.sendRequest(obj("action","routines","op",active?"pause":"resume","id",val(row,"id")),r->load()));
            });
        }
        if(rows.isEmpty())m.add(m.main,m.muted("Nenhuma rotina disponível."));
    }
    NumberPicker dial(LinearLayout clock,String desc,int max,int value){
        NumberPicker picker=m.put(clock,new NumberPicker(m),96,W,0);
        picker.setContentDescription(desc);picker.setMaxValue(max);
        picker.setFormatter(n->String.format(Locale.ROOT,"%02d",n));picker.setValue(value);
        return picker;
    }
    void schedule(){
        if(m.agent.isEmpty()){m.go(AGENTS);return;}
        LinearLayout box=m.col();String[] agent={m.agent},preset={"daily"};int[] time={9,0};
        EditText name=field(box,"Nome","",1,80);
        TextView actor=m.add(box,m.chip(m.name()+"  ▾",false,()->{}));m.gap(box,9);
        actor.setOnClickListener(v->{
            List<JSONObject> all=m.rows("agents");String[] names=new String[all.size()];
            for(int i=0;i<names.length;i++)names[i]=val(all.get(i),"name");
            int current=-1;
            for(int i=0;i<names.length;i++)if(agent[0].equals(val(all.get(i),"id")))current=i;
            m.shell.choices("Agente",names,current,i->{
                agent[0]=val(all.get(i),"id");actor.setText(names[i]+"  ▾");
            });
        });
        EditText prompt=field(box,"Pedido","",6,24000);
        TextView repeat=m.add(box,m.chip("Diariamente  ▾",false,()->{}));m.gap(box,9);
        String[] periods={"Diariamente","Segunda a sexta","Toda segunda-feira"};
        List<String> keys=Arrays.asList("daily","weekdays","weekly");
        repeat.setOnClickListener(v->m.shell.choices("Frequência",periods,keys.indexOf(preset[0]),i->{
            preset[0]=keys.get(i);repeat.setText(periods[i]+"  ▾");
        }));
        TextView at=m.add(box,m.chip("09:00  ▾",false,()->{}));m.gap(box,12);
        at.setOnClickListener(v->{
            MobileShell.Sheet sheet=m.shell.new Sheet("Horário","Hora local do computador");
            LinearLayout clock=m.add(sheet.options,m.row());clock.setGravity(C);
            NumberPicker hour=dial(clock,"Horas",23,time[0]);
            m.add(clock,m.label(":",24,WHITE,m.bold));
            NumberPicker minute=dial(clock,"Minutos",59,time[1]);
            sheet.buttons("Cancelar","Confirmar",()->{
                hour.clearFocus();minute.clearFocus();
                time[0]=hour.getValue();time[1]=minute.getValue();
                at.setText(String.format(Locale.ROOT,"%02d:%02d  ▾",time[0],time[1]));
                sheet.dialog.dismiss();
            });
            sheet.show();
        });
        m.add(box,m.muted("Usa a cota da sua conta. A rotina fica salva no computador mesmo depois de desconectar o celular."));
        formDialog("Nova automação",box,d->{
            if(blank(name)||blank(prompt)){m.notifyUser("Informe o nome e o pedido.");return;}
            JSONObject req=obj("action","routines","op","create","agent",agent[0],"name",name.getText().toString(),
                "prompt",prompt.getText().toString(),"preset",preset[0]);
            set(req,"hour",time[0]);set(req,"minute",time[1]);m.sendRequest(req,r->{d.dismiss();load();});
        });
    }
}
