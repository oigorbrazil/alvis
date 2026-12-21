package app.opusagent.mobile;

import static app.opusagent.mobile.Main.*;
import android.app.Dialog;
import android.text.InputFilter;
import android.view.*;
import android.widget.*;
import java.util.*;
import java.util.function.Consumer;
import java.text.SimpleDateFormat;
import org.json.*;

/** Personal notebook. Keep the same connection for the entire edit. */
final class NotebookPage {
    private final Main m;
    private final Link link;
    private final String project;
    private final LinearLayout container;
    private final Dialog dialog;
    private final LinearLayout root;
    private LinearLayout list;
    private ScrollView scroll;
    private TextView status, pin, archive;
    private EditText title, text;
    private String query="", id="", revision="";
    private boolean archived, pinned, archiveList, editing, dirty, saving, leaving;
    private int version, page;
    private final Runnable delayedSearch=this::load;
    private final Runnable delayedSave=()->save(false);
    private static final int GOLD=0xffffcf56;

    NotebookPage(Main m){
        this.m=m;container=m.main;link=m.pc;project=m.project;
        root=m.col();root.setBackgroundColor(BG);
        dialog=new Dialog(m,android.R.style.Theme_Material_NoActionBar){
            @Override public void onBackPressed(){back();}
        };
    }
    void open(){
        if(link==null||!m.online){
            m.shortcut("pc","Conectar computador","Suas anotações ficam no PC.",()->m.go(PCS));return;
        }
        if(!m.catalog.optBoolean("notebook")){
            m.add(container,m.text("Permitir acesso às anotações"));
            m.gap(container,12);
            m.add(container,m.muted("No Alvis atualizado do PC, abra Conta → Permissões ao lado deste celular e marque Anotações. Salve e atualize a sessão."));
            m.shortcut("pc","Ver sessões","",()->m.go(PCS));return;
        }
        dialog.setContentView(root);
        Window w=dialog.getWindow();
        w.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        w.setStatusBarColor(BG);w.setNavigationBarColor(BG);
        root.setOnApplyWindowInsetsListener((v,i)->{
            v.setPadding(i.getSystemWindowInsetLeft()+m.dp(16),i.getSystemWindowInsetTop()+m.dp(6),
                i.getSystemWindowInsetRight()+m.dp(16),i.getSystemWindowInsetBottom()+m.dp(10));return i;
        });
        browse();
    }
    private void cancelTimers(){
        m.ui.removeCallbacks(delayedSearch);m.ui.removeCallbacks(delayedSave);
    }
    private void back(){
        if(!editing){dialog.dismiss();return;}
        if(saving){leaving=true;return;}
        if(dirty){save(true);return;}
        browse();
    }
    private void call(JSONObject request,Consumer<JSONObject> done){
        int ticket=++version;
        set(request,"action","notebook");set(request,"project",project);
        m.io.execute(()->{
            try{
                if(m.pc!=link)throw new java.io.IOException("Conexão encerrada");
                JSONObject result=link.call(request);
                m.ui.post(()->{
                    if(m.isDestroyed()||ticket!=version||m.main!=container||m.pc!=link)return;
                    done.accept(result);
                });
            }catch(Exception error){
                m.ui.post(()->{
                    if(m.isDestroyed()||ticket!=version||m.main!=container||m.pc!=link)return;
                    saving=leaving=false;
                    String reason=error instanceof ActionError?error.getMessage():"Confira a conexão com o PC e tente novamente.";
                    status.setText(reason);
                    if(editing)recovery(reason);
                });
            }
        });
    }
    private void recovery(String reason){
        cancelTimers();
        MobileShell.Sheet sheet=m.shell.new Sheet("Nota não salva",NOTEBOOK);
        sheet.message(reason);
        sheet.action("check","Tentar novamente","",()->save(false));
        sheet.action("plus","Salvar como nova nota","Manter a versão do computador",()->{
            revision="";id=freshId();archived=false;archiveList=false;dirty=true;save(false);
        });
        sheet.action("close","Descartar alterações locais","Voltar à lista de notas",this::browse);
        sheet.show();
    }
    private TextView action(LinearLayout parent,String label,Runnable command){
        TextView v=m.add(parent,m.label(label,15,GOLD,m.medium));m.pad(v,9,12);m.tap(v,label,command);return v;
    }
    private void browse(){
        cancelTimers();version++;editing=dirty=saving=leaving=false;
        if(dialog.isShowing())dialog.dismiss();
        container.removeAllViews();
        LinearLayout top=m.add(container,m.row());
        EditText field=m.flex(top,m.input("Buscar nas notas"));field.setSingleLine();field.setText(query);
        field.setBackground(m.bg(PANEL,16,0));m.pad(field,14,9);
        m.watch(field,s->{query=s;page=0;m.ui.removeCallbacks(delayedSearch);m.ui.postDelayed(delayedSearch,300);});
        m.gap(top,8);
        m.put(top,m.button("edit","Nova anotação",BG,GOLD,()->edit(null)),44,44,0);
        m.gap(container,12);
        LinearLayout filters=m.add(container,m.row());
        m.add(filters,m.chip("Notas",!archiveList,()->{archiveList=false;page=0;browse();}));m.gap(filters,8);
        m.add(filters,m.chip("Arquivadas",archiveList,()->{archiveList=true;page=0;browse();}));
        m.gap(container,10);status=m.add(container,m.label("",13,SUB,m.normal));
        m.flex(filters,m.row());
        action(filters,"Atualizar",this::load);
        scroll=m.scroll;list=m.add(container,m.col());
        load();
    }
    private void load(){
        if(editing||container!=m.main)return;
        status.setText("Consultando o Cérebro…");
        JSONObject req=obj("op","list","query",query);set(req,"archived",archiveList);set(req,"page",page);
        call(req,r->{
            int total=r.optInt("total"),size=r.optInt("pageSize",30);
            if(page>0&&page*size>=total){page--;load();return;}
            status.setText(total==0?"Nenhuma nota encontrada":total+(total==1?" nota":" notas")+" · Second Brain");
            list.removeAllViews();String last="";
            for(JSONObject item:list(r.optJSONArray("entries"))){
                boolean fixed=item.optBoolean("pinned");
                String group=fixed?"Fixadas":"Recentes";
                if(!last.equals(group)){
                    m.gap(list,14);m.add(list,m.label(group,16,WHITE,m.bold));last=group;
                }
                m.gap(list,7);
                LinearLayout tile=m.add(list,m.col());tile.setBackground(m.bg(PANEL,16,0));m.pad(tile,14,14);
                m.add(tile,m.one(m.text(val(item,"title"))));m.gap(tile,5);
                String time=new SimpleDateFormat("dd MMM · HH:mm",Locale.getDefault()).format(new Date(item.optLong("modified")));
                m.add(tile,m.one(m.muted(time+"   "+val(item,"preview"))));
                m.tap(tile,val(item,"title"),()->{
                    cancelTimers();status.setText("Abrindo…");
                    call(obj("op","read","id",val(item,"id")),this::edit);
                });
            }
            if(total==0&&!archiveList&&query.isEmpty())action(list,"Criar primeira nota",()->edit(null));
            LinearLayout pages=m.add(list,m.row());
            if(page>0)action(pages,"Anterior",()->{page--;load();});
            if((page+1)*size<total)action(pages,"Próxima",()->{page++;load();});
            scroll.scrollTo(0,0);
        });
    }
    private String freshId(){return m.uid().replace("-","")+".md";}
    private void edit(JSONObject item){
        if(val(item,"text").length()>40000||val(item,"title").length()>180){
            status.setText("Esta nota é grande demais. Abra no Cérebro do PC.");return;
        }
        version++;cancelTimers();editing=true;dirty=saving=leaving=false;
        id=item==null?freshId():val(item,"id");revision=val(item,"revision");
        pinned=item!=null&&item.optBoolean("pinned");archived=item!=null&&item.optBoolean("archived");
        dialog.show();dialog.getWindow().setLayout(F,F);
        root.removeAllViews();
        LinearLayout top=m.add(root,m.row());
        action(top,"‹ Notas",this::back);
        m.flex(top,m.one(m.muted(NOTEBOOK)));
        action(top,"Concluir",this::back);
        status=m.add(root,m.label(item==null?"Nova nota · Second Brain":"Salva no Cérebro",13,SUB,m.normal));
        m.gap(root,10);
        title=m.add(root,m.input("Título"));title.setTextSize(25);title.setTypeface(m.bold);
        title.setSingleLine();title.setFilters(new InputFilter[]{new InputFilter.LengthFilter(180)});title.setText(val(item,"title"));
        text=m.flex(root,m.input("Escreva uma nota…"));text.setMaxLines(Integer.MAX_VALUE);
        text.setGravity(Gravity.TOP|Gravity.START);text.setLineSpacing(m.dp(4),1);text.setTypeface(m.normal);
        text.setFilters(new InputFilter[]{new InputFilter.LengthFilter(40000)});text.setText(val(item,"text"));
        LinearLayout tools=m.strip(root);
        action(tools,"Aa",()->prefix("## "));
        action(tools,"• Lista",()->prefix("- "));
        action(tools,"☑ Item",()->prefix("- [ ] "));
        pin=action(tools,"Fixar",()->{pinned=!pinned;options();changed();});
        archive=action(tools,"Arquivar",()->{archived=!archived;options();changed();save(true);});
        options();
        m.watch(title,s->changed());m.watch(text,s->changed());
        if(item==null){archiveList=false;query="";page=0;title.requestFocus();}
    }
    private void options(){
        pin.setText(pinned?"Desafixar":"Fixar");archive.setText(archived?"Restaurar":"Arquivar");
    }
    private void prefix(String mark){
        String content=text.getText().toString();int at=Math.max(0,text.getSelectionStart());
        int start=content.lastIndexOf('\n',at-1)+1;
        for(String old:new String[]{"- [x] ","- [ ] ","## ","- ",""}){
            if(!content.startsWith(old,start))continue;
            if(old.equals(mark))mark=old.equals("- [ ] ")?"- [x] ":"";
            text.getText().replace(start,start+old.length(),mark);text.requestFocus();
            text.setSelection(Math.min(text.length(),start+mark.length()));break;
        }
    }
    private void changed(){
        dirty=!revision.isEmpty()||!(title.getText().toString()+text.getText()).trim().isEmpty();
        status.setText(dirty?"Alterações pendentes":"Nova nota");m.ui.removeCallbacks(delayedSave);
        if(dirty)m.ui.postDelayed(delayedSave,1100);
    }
    private void save(boolean exit){
        leaving|=exit;
        if(saving)return;
        if(!dirty){if(leaving)browse();return;}
        cancelTimers();saving=true;status.setText("Salvando…");
        String titleValue=title.getText().toString(),content=text.getText().toString();
        boolean fixed=pinned,filed=archived;
        JSONObject req=obj("op",revision.isEmpty()?"record":"update","id",id,"revision",revision,"title",titleValue,"text",content);
        set(req,"pinned",fixed);set(req,"archived",filed);
        call(req,r->{
            saving=false;revision=val(r,"revision");id=val(r,"id");
            dirty=!titleValue.contentEquals(title.getText())||!content.contentEquals(text.getText())||fixed!=pinned||filed!=archived;
            if(dirty){save(leaving);return;}
            status.setText("Salva no Cérebro");
            if(leaving)browse();
        });
    }
}
