package app.opusagent.mobile;

import static app.opusagent.mobile.Main.*;
import android.app.Dialog;
import android.graphics.Color;
import android.graphics.ColorMatrixColorFilter;
import android.graphics.Matrix;
import android.graphics.drawable.ColorDrawable;
import java.util.function.IntConsumer;
import android.view.*;
import android.widget.*;
import java.util.*;
import org.json.*;

/** The phone shell owns the transient navigation, not the project or the connection. */
final class MobileShell {
    private final Main m;
    private static final int DOCK=0xff151515, ACTIVE=0xff30302f;
    private static final String[] CORE={CHAT,TASK,MAKE,NOTEBOOK};
    private static final String[] MARK={"chat","tasks","make","book"};
    private static final String[] ROUTES={HOME,AGENTS,CHAT,TASK,MAKE,NOTEBOOK,NOTES,FILES,AUTO,APPS,PCS};
    private static final String[] ICONS={"grid","bot","chat","tasks","make","edit","book","folder","clock","stack","pc"};
    private LinearLayout dock;
    private FrameLayout shade;
    private LinearLayout panel;
    private String previous=CHAT, underlying=CHAT;
    private boolean keyboard;

    MobileShell(Main main){m=main;}
    boolean core(){return Arrays.asList(CORE).contains(m.tab);}
    void entering(String route){
        if(core())previous=m.tab;
        if(!Arrays.asList(CORE).contains(route)&&!route.equals(m.tab))underlying=m.tab;
    }
    String back(){
        if(m.pc==null)return PCS;
        if(m.tab.equals(PAIR))return PCS;
        if(m.tab.equals(DETAIL))return PCS;
        if(m.tab.equals(FILES)||m.tab.equals(NOTES)||m.tab.equals(AUTO))
            return underlying.equals(MORE)?MORE:previous;
        return CHAT.equals(m.tab)||core()?CHAT:previous;
    }
    void reset(){
        dock=null;shade=null;panel=null;
    }
    void keyboard(boolean open){
        keyboard=open;
        if(dock!=null)dock.setVisibility(open?View.GONE:View.VISIBLE);
    }
    private ImageView circle(LinearLayout box,String icon,String desc,int color,int fill,Runnable action){
        ImageView button=m.put(box,m.button(icon,desc,color,fill,action),48,48,0);
        m.pad(button,12,12);return button;
    }
    void brand(LinearLayout parent,int size){
        ImageView image=m.put(parent,new ImageView(m),size,size,0);
        image.setImageResource(m.getResources().getIdentifier("alvis","drawable",m.getPackageName()));
        // Map the two-tone logo's red channel to opacity, just like the desktop stencil.
        float gain=255f/(248-16);
        image.setColorFilter(new ColorMatrixColorFilter(new float[]{
            0,0,0,0,248, 0,0,0,0,243, 0,0,0,0,233, gain,0,0,0,-16*gain
        }));
        Matrix fit=new Matrix();
        float side=m.dp(size)/.72f;
        fit.setScale(side/image.getDrawable().getIntrinsicWidth(),side/image.getDrawable().getIntrinsicHeight());
        fit.postTranslate(-.13f*side,-.13f*side);
        image.setScaleType(ImageView.ScaleType.MATRIX);
        image.setImageMatrix(fit);
    }
    void navigation(LinearLayout page){
        if(!core())return;
        dock=m.add(page,m.row());dock.setPadding(m.dp(16),m.dp(5),m.dp(16),m.dp(10));
        dock.setVisibility(keyboard?View.GONE:View.VISIBLE);
        LinearLayout group=m.put(dock,m.row(),0,60,1);group.setBackground(m.bg(DOCK,32,LINE));m.pad(group,4,4);
        for(int i=0;i<CORE.length;i++){
            String route=CORE[i];boolean active=m.tab.equals(route);
            String description=route.equals(CHAT)?"Chat":route;
            ImageView icon=m.put(group,m.glyph(MARK[i]+(active&&!route.equals(NOTEBOOK)?"_on":""),active?WHITE:MUTED,22),0,50,1);
            m.pad(icon,12,12);icon.setBackground(m.bg(active?ACTIVE:0,28,active?0xff858582:0));
            icon.setSelected(active);m.tap(icon,description,()->{
                if(route.equals(m.tab)){
                    if(route.equals(CHAT))m.scroll.smoothScrollTo(0,m.main.getHeight());
                    else m.scroll.smoothScrollTo(0,0);
                }else m.go(route);
            });
        }
        m.gap(dock,9);
        ImageView pc=m.put(dock,m.glyph("pc",MUTED,24),60,60,0);
        m.pad(pc,17,17);pc.setBackground(m.bg(DOCK,32,LINE));m.tap(pc,"Sessões e computadores",()->m.go(PCS));
    }
    void rail(LinearLayout box){
        m.pad(box,12,16);
        LinearLayout logo=m.add(box,m.row());m.pad(logo,9,10);brand(logo,28);
        m.gap(logo,9);m.add(logo,m.text("Alvis"));m.gap(box,15);
        for(int i=0;i<ROUTES.length;i++){
            String route=ROUTES[i];
            line(box,ICONS[i],route.equals(CHAT)?"Chat":route,"",m.tab.equals(route),MUTED,()->m.go(route));
        }
    }
    private String initials(){
        StringBuilder result=new StringBuilder();
        for(String word:val(m.catalog,"profile").trim().split("\\s+"))
            if(!word.isEmpty()&&result.length()<2)result.appendCodePoint(Character.toUpperCase(word.codePointAt(0)));
        return result.length()==0?"OA":result.toString();
    }
    void header(LinearLayout head){
        m.pad(head,core()?16:10,8);
        if(core()){
            circle(head,"menu","Projetos, agentes e conversas",WHITE,PILL,this::drawer);
            LinearLayout center=m.flex(head,m.row());center.setGravity(C);m.pad(center,7,0);
            if(m.tab.equals(CHAT)){
                LinearLayout agent=m.add(center,m.row());agent.setBackground(m.bg(PILL,28,0));
                agent.setMinimumHeight(m.dp(48));m.pad(agent,11,6);
                ImageView box=m.put(agent,m.glyph("box",PINK,17),28,28,0);
                box.setBackground(m.bg(0xff300d1b,17,0));m.pad(box,5,5);m.gap(agent,8);
                TextView name=m.add(agent,m.one(m.label(m.name(),16,WHITE,m.bold)));name.setMaxWidth(m.dp(156));
                m.gap(agent,4);m.tap(agent,"Opções de "+m.name(),m::chatMenu);
            }else{
                LinearLayout label=m.add(center,m.col());label.setGravity(C);
                m.add(label,m.center(m.one(m.label(m.tab,18,WHITE,m.bold))));
                if(m.tab.equals(MAKE)){
                    LinearLayout sub=m.put(label,m.row(),W,W,0);m.ico(sub,"box",PINK,14);m.gap(sub,5);
                    m.add(sub,m.one(m.label(m.name(),12,MUTED,m.medium))).setMaxWidth(m.dp(114));
                    m.tap(label,"Trocar agente",()->m.chooseAgent(MAKE));
                }
            }
            LinearLayout actions=m.add(head,m.row());actions.setBackground(m.bg(PILL,28,0));
            ImageView apps=m.put(actions,m.button("grid","Conectores",WHITE,0,()->m.go(APPS)),46,48,0);
            m.pad(apps,11,11);
            TextView profile=m.put(actions,m.center(m.one(m.label(initials(),16,WHITE,m.bold))),46,48,0);
            m.tap(profile,"Perfil e ferramentas do projeto",()->m.go(MORE));
            return;
        }
        boolean nested=m.tab.equals(DETAIL)||m.tab.equals(PAIR);
        boolean apps=m.tab.equals(APPS);
        circle(head,nested?"back":"close","Voltar",WHITE,apps?PILL:0,m::onBackPressed);
        if(apps){
            m.flex(head,new Space(m));JSONArray linked=m.catalog.optJSONArray("connected");
            int n=linked==null?0:linked.length();
            TextView badge=m.add(head,m.chip(n+(n==1?" conectado":" conectados"),false,()->{m.category="Conectados";m.render();}));
            badge.setBackground(m.bg(PILL,26,LINE));m.gap(head,6);
            return;
        }
        m.flex(head,m.center(m.one(m.label(m.tab.equals(MORE)?"Meu espaço":m.tab,18,WHITE,m.bold))));
        if(m.tab.equals(PCS)&&m.account!=null&&m.account.state!=null)
            circle(head,"refresh","Atualizar computadores",WHITE,0,m::devices);
        else if(m.pc!=null&&!m.tab.equals(PAIR))
            circle(head,"refresh","Atualizar",WHITE,0,()->{if(m.isTool())m.loadTool();else m.refresh();});
        else m.gap(head,48);
    }
    private LinearLayout line(LinearLayout parent,String icon,String title,String sub,boolean selected,int tint,Runnable action){
        LinearLayout line=m.add(parent,m.row());m.pad(line,12,11);line.setMinimumHeight(m.dp(48));
        line.setBackground(m.bg(selected?ACTIVE:0,21,selected?0xff767571:0));
        m.ico(line,icon,tint,21);m.gap(line,12);
        LinearLayout copy=m.flex(line,m.col());m.add(copy,m.one(m.label(title,16,WHITE,selected?m.bold:m.medium)));
        if(!sub.isEmpty()){m.gap(copy,4);m.add(copy,m.one(m.label(sub,13,MUTED,m.normal)));}
        line.setSelected(selected);m.tap(line,title,action);
        return line;
    }
    void closeDrawer(){
        if(!m.drawer||panel==null)return;
        m.drawer=false;LinearLayout old=panel;FrameLayout dim=shade;
        m.page.animate().translationX(0).setDuration(190).start();
        old.animate().translationX(-old.getWidth()).setDuration(185).withEndAction(()->m.root.removeView(old)).start();
        dim.animate().alpha(0).setDuration(180).withEndAction(()->m.root.removeView(dim)).start();
        panel=null;shade=null;
    }
    void drawer(){
        if(m.sending||m.drawer)return;
        m.hideKeys();m.drawer=true;
        int width=Math.min(m.root.getWidth()-m.dp(60),m.dp(370));
        if(width<=0){m.drawer=false;return;}
        shade=new FrameLayout(m);shade.setBackgroundColor(0x88000000);
        m.root.addView(shade,new FrameLayout.LayoutParams(F,F));m.tap(shade,"Fechar menu",this::closeDrawer);
        panel=m.col();panel.setBackgroundColor(BG);panel.setClickable(true);m.pad(panel,14,14);
        m.root.addView(panel,new FrameLayout.LayoutParams(width,F));
        panel.setTranslationX(-width);panel.animate().translationX(0).setDuration(220).start();
        shade.setAlpha(0);shade.animate().alpha(1).setDuration(200).start();
        m.page.animate().translationX(width).setDuration(220).start();
        m.put(panel,new View(m),F,1,0).setBackgroundColor(Color.TRANSPARENT);
        LinearLayout top=m.add(panel,m.row());m.pad(top,9,6);
        brand(top,36);
        m.gap(top,10);m.flex(top,m.one(m.label("Alvis",20,WHITE,m.bold)));
        m.btn(top,"close","Fechar menu",this::closeDrawer);
        m.gap(panel,8);m.put(panel,new View(m),F,1,0).setBackgroundColor(LINE);m.gap(panel,8);
        ScrollView scroll=m.flex(panel,new ScrollView(m));scroll.setVerticalScrollBarEnabled(false);
        LinearLayout body=m.col();scroll.addView(body);
        String project=val(m.catalog,"project");
        LinearLayout group=line(body,"stack",project.isEmpty()?"Projetos":project,val(m.catalog,"profile"),false,ORANGE,m::projects);
        m.ico(group,"down",MUTED,16);
        line(body,"bot",m.name(),"Trocar ou configurar agente",false,WHITE,()->m.go(AGENTS));
        LinearLayout threads=m.add(body,m.col());threads.setPadding(m.dp(18),0,0,0);
        for(JSONObject c:m.sortedChats()){
            if(!m.agent.equals(val(c,"agent_id")))continue;
            boolean selected=m.chat.equals(val(c,"id"));
            String icon=c.optBoolean("task")?"tasks":c.optBoolean("pinned")?"pin":"box";
            LinearLayout thread=line(threads,icon,val(c,"title"),"",selected,PINK,()->m.open(c));
            if("needs_input".equals(val(c,"state")))m.put(thread,new View(m),8,8,0).setBackground(m.bg(ORANGE,5,0));
            m.gap(threads,3);
        }
        line(threads,"plus","Nova conversa","",false,WHITE,m::newChat);
        m.gap(body,14);m.put(body,new View(m),F,1,0).setBackgroundColor(LINE);m.gap(body,10);
        for(int i=0;i<ROUTES.length;i++){
            if(!Arrays.asList(HOME,NOTEBOOK,NOTES,FILES,AUTO,APPS).contains(ROUTES[i]))continue;
            String tab=ROUTES[i];line(body,ICONS[i],tab,"",false,MUTED,()->m.go(tab));
        }
        m.gap(panel,10);
        line(panel,"pc","Sessões",m.online?val(m.catalog,"computer"):"Conectar computador",false,m.online?GREEN:MUTED,()->m.go(PCS));
    }

    /** Only the body scrolls, so the title and actions stay reachable with the keyboard open. */
    final class Sheet {
        final Dialog dialog=new Dialog(m);
        final LinearLayout options=m.col(),box=m.col();
        Sheet(String title,String sub){this(title,sub,null,MUTED);}
        Sheet(String title,String sub,ImageView logo,int tint){
            dialog.requestWindowFeature(Window.FEATURE_NO_TITLE);
            dialog.setCanceledOnTouchOutside(true);
            m.pad(box,16,0);
            box.setBackground(m.bg(0xff1b1b1a,28,0xff383836));
            LinearLayout grip=m.add(box,m.row());grip.setGravity(C);
            grip.setMinimumHeight(m.dp(24));
            m.put(grip,new View(m),36,4,0).setBackground(m.bg(0xff62625f,4,0));
            grip.setOnTouchListener(new View.OnTouchListener(){
                float start;
                public boolean onTouch(View v,MotionEvent event){
                    switch(event.getActionMasked()){
                        case MotionEvent.ACTION_DOWN:box.animate().cancel();start=event.getRawY();break;
                        case MotionEvent.ACTION_MOVE:box.setTranslationY(Math.max(0,event.getRawY()-start));break;
                        case MotionEvent.ACTION_UP:
                            if(box.getTranslationY()>m.dp(62)){dialog.cancel();break;}
                            box.animate().translationY(0).setDuration(150).start();break;
                        case MotionEvent.ACTION_CANCEL:box.animate().translationY(0).setDuration(150).start();break;
                    }
                    return true;
                }
            });
            LinearLayout bar=m.add(box,m.row());m.pad(bar,4,0);
            if(logo!=null){m.put(bar,logo,48,48,0);m.gap(bar,13);}
            LinearLayout copy=m.flex(bar,m.col());
            TextView heading=m.add(copy,m.label(title,20,WHITE,m.bold));
            heading.setMaxLines(2);heading.setEllipsize(android.text.TextUtils.TruncateAt.END);
            if(!sub.isEmpty()){
                m.gap(copy,4);m.add(copy,m.one(m.label(sub,13,tint,m.medium)));
            }
            m.gap(bar,8);
            ImageView close=m.put(bar,m.button("close","Fechar",WHITE,PILL,dialog::dismiss),44,44,0);
            m.pad(close,12,12);
            m.gap(box,14);
            ScrollView view=m.put(box,new ScrollView(m),F,W,1);
            view.addView(options);view.setVerticalScrollBarEnabled(false);
            m.pad(options,4,2);m.gap(box,16);
            dialog.setContentView(box);
        }
        void action(String icon,String title,String sub,Runnable run){
            line(options,icon,title,sub,false,MUTED,()->{dialog.dismiss();run.run();});
        }
        void message(String value){
            TextView text=m.add(options,m.label(value,15,MUTED,m.normal));
            text.setLineSpacing(m.dp(4),1);
        }
        // The caller dismisses after validation or a successful save.
        void buttons(String cancel,String confirm,Runnable accept){
            LinearLayout buttons=m.add(box,m.row());
            TextView back=m.put(buttons,m.chip(cancel,false,dialog::dismiss),0,W,1);
            m.gap(buttons,10);
            TextView next=m.put(buttons,m.chip(confirm,true,accept),0,W,1.45f);
            for(TextView v:new TextView[]{back,next}){m.pad(v,8,12);v.setMinHeight(m.dp(48));}
            m.gap(box,16);
        }
        void show(){
            Window window=dialog.getWindow();
            window.setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
            window.setGravity(Gravity.BOTTOM|Gravity.CENTER_HORIZONTAL);window.setDimAmount(.58f);
            window.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
            int secure=WindowManager.LayoutParams.FLAG_SECURE;
            if((m.getWindow().getAttributes().flags&secure)!=0)window.addFlags(secure);
            WindowManager.LayoutParams params=window.getAttributes();
            params.y=m.dp(10);window.setAttributes(params);
            int width=m.root.getWidth();
            if(width==0)width=m.getResources().getDisplayMetrics().widthPixels;
            window.setLayout(Math.min(width-m.dp(20),m.dp(510)),W);
            dialog.show();
            box.setTranslationY(m.dp(36));box.setAlpha(.5f);
            box.animate().alpha(1).translationY(0).setDuration(180).start();
        }
    }
    void choices(String title,String[] items,int selected,IntConsumer choose){
        Sheet sheet=new Sheet(title,"");
        for(int i=0;i<items.length;i++){
            int index=i;
            LinearLayout row=m.add(sheet.options,m.row());
            m.pad(row,14,12);row.setMinimumHeight(m.dp(50));
            row.setBackground(m.bg(i==selected?ACTIVE:0,18,0));
            m.flex(row,m.label(items[i],16,WHITE,m.medium));
            if(i==selected){m.gap(row,8);m.ico(row,"check",WHITE,20);row.setSelected(true);}
            m.tap(row,items[i],()->{sheet.dialog.dismiss();choose.accept(index);});
        }
        sheet.show();
    }
    void confirm(String title,String message,String cancel,String confirm,Runnable action){
        Sheet sheet=new Sheet(title,"");
        sheet.message(message);
        sheet.buttons(cancel,confirm,()->{sheet.dialog.dismiss();action.run();});
        sheet.show();
    }
    void composerMenu(boolean task){
        Sheet s=new Sheet(task?"Opções da tarefa":"Opções da conversa",m.name());
        if(m.online){
            s.action("bot","Modelo",m.modelLabel(),m::chooseModel);
            s.action("folder","Permissão do próximo pedido",m.edit?"Permitir edição":"Somente leitura",m::choosePermission);
            if(!task){
                s.action("plus","Nova conversa","",m::newChat);
                s.action("chat","Detalhes da conversa","Resumo, contexto e organização",m::chatMenu);
            }
            s.action("shuffle","Trocar de agente","",()->m.chooseAgent(task?TASK:CHAT));
        }
        if(!task)s.action("make","Criar a partir de um modelo","",()->m.go(MAKE));
        s.action("grid","Conectores","",()->m.go(APPS));
        s.show();
    }
}
