package app.opusagent.mobile;

import android.app.*;
import android.os.*;
import android.graphics.*;
import android.graphics.drawable.*;
import android.view.*;
import android.view.inputmethod.InputMethodManager;
import android.widget.*;
import android.content.*;
import android.speech.RecognizerIntent;
import android.text.*;
import org.json.*;
import java.io.*;
import java.util.*;
import java.util.concurrent.*;
import java.util.function.Consumer;
import java.text.SimpleDateFormat;

public final class Main extends Activity {
    static final int BG=0xff0c0c0c, PANEL=0xff20201f, PILL=0xff2c2c2b, LINE=0xff454442,
        WHITE=0xfff6f5f2, MUTED=0xffc6c4bb, SUB=0xff94928d, ORANGE=0xffe38860,
        PINK=0xffed91ae, GREEN=0xff9edbb0, BLUE=0xff9ac8ff, F=-1, W=-2, C=Gravity.CENTER;
    static final String CHAT="Conversa", TASK="Tarefas", MAKE="Criar", APPS="Conectores", PCS="Sessões",
        DETAIL="Detalhes", AGENTS="Agentes", PAIR="Conectar computador";
    static final String[] TITLES={"Roteiro de slides","Prioridades do dia","Triagem de e-mails","Página de projeto"};
    static final String[] BLURBS={"Estrutura e texto para cada slide","Organize os próximos passos","Separe as respostas urgentes","Um resumo pronto para compartilhar"};
    static final String[] PROMPTS={"Crie uma apresentação com títulos e tópicos por slide sobre ",
        "Monte uma lista de prioridades para hoje com base em ","Organize por urgência e sugira respostas para estes e-mails: ",
        "Escreva em Markdown uma página de projeto sobre "};
    final Handler ui=new Handler(Looper.getMainLooper());
    final ExecutorService io=Executors.newSingleThreadExecutor();
    final Map<String,Bitmap> icons=new HashMap<>();
    final Map<String,String> drafts=new HashMap<>();
    Typeface normal,bold,medium;
    FrameLayout root;
    LinearLayout page, main, messages, footer;
    ScrollView scroll;
    EditText composer;
    SharedPreferences prefs;
    static final String HOME="Início",MORE="Mais",FILES="Arquivos",NOTEBOOK="Anotações",NOTES="Cérebro",AUTO="Automações";
    final MobileShell shell=new MobileShell(this);
    final ProjectTools tools=new ProjectTools(this);
    String project="", provider="", model="";
    boolean edit=false, restoring=false, accessTab=false;
    String deviceCheck="";
    JSONObject checkpoint;
    String tab=CHAT, agent="", chat="", error="", query="", category="Todos", lastCheck="", currentTurn="";
    String pendingCode="", template="", voiceKey="",pendingDraft="",pendingTab="";
    boolean online, sending, older, drawer, active, polling, descending=true, grid, showHero=true, paused;
    int generation, queued, shuffle;
    boolean guides, waits;
    JSONArray steering=new JSONArray();
    TextView guide;
    Link pc;
    Account account;
    JSONObject catalog=new JSONObject();
    JSONArray services=new JSONArray(),turns=new JSONArray();
    final Random random=new Random();

    @Override public void onCreate(Bundle state){
        super.onCreate(state);
        prefs=getSharedPreferences("opus",MODE_PRIVATE);
        getWindow().setStatusBarColor(BG);
        getWindow().setNavigationBarColor(BG);
        if(state!=null)tab=state.getString("page",CHAT);
        if(Build.VERSION.SDK_INT>=30)getWindow().setDecorFitsSystemWindows(false);
        normal=font("Medium"); medium=font("SemiBold");bold=font("Bold");
        try(InputStream in=getAssets().open("services.json");Scanner scanner=new Scanner(in,"UTF-8")){
            services=new JSONArray(scanner.useDelimiter("\\A").next());
        }catch(Exception e){throw new IllegalStateException(e);}
        root=new FrameLayout(this);
        root.setBackgroundColor(BG);
        if(Build.VERSION.SDK_INT>=30)root.setOnApplyWindowInsetsListener((v,i)->{
            android.graphics.Insets pad=i.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.displayCutout()|WindowInsets.Type.ime());
            root.setPadding(pad.left,pad.top,pad.right,pad.bottom);
            shell.keyboard(i.isVisible(WindowInsets.Type.ime()));
            return i;
        });
        if(Build.VERSION.SDK_INT<30)root.getViewTreeObserver().addOnGlobalLayoutListener(()->{
            Rect visible=new Rect();root.getWindowVisibleDisplayFrame(visible);
            shell.keyboard(root.getRootView().getHeight()-visible.bottom>dp(110));
        });
        setContentView(root);
        try(InputStream in=getAssets().open("account.json");Scanner scanner=new Scanner(in,"UTF-8")){
            account=new Account(new JSONObject(scanner.useDelimiter("\\A").next()),getSharedPreferences("identity",MODE_PRIVATE));
        }catch(Exception e){error="Falha ao abrir a conta. Tente reiniciar o aplicativo.";}
        try{
            pc=Session.read(prefs);
            agent=prefs.getString("agent","");
            chat=prefs.getString("chat","");
        }catch(Exception ignored){}
        render();
        if(pc!=null) refresh();
        else if(account!=null){
            tab=PCS;render();
            if(account.state!=null){restoring=true;devices();}
        }
    }
    protected void onSaveInstanceState(Bundle state){super.onSaveInstanceState(state);state.putString("page",tab);}
    protected void onResume(){super.onResume();active=true;ui.post(tick);}
    protected void onPause(){active=false;ui.removeCallbacks(tick);super.onPause();}
    protected void onDestroy(){generation++;if(account!=null)account.cancel();if(pc instanceof CloudLink)((CloudLink)pc).close();io.shutdownNow();ui.removeCallbacksAndMessages(null);super.onDestroy();}
    final Runnable tick=new Runnable(){public void run(){
        if(active && !shownScreen.equals(ScreenShare.destination))render();
        if(active && !sending && !polling && !drawer && online && pc!=null){
            if(tab.equals(CHAT)&&!chat.isEmpty())load(false,false);
            else if(tab.equals(TASK)||tab.equals(MAKE)||tab.equals(HOME)||tab.equals(AGENTS))refresh();
        }
        if(active)ui.postDelayed(this,currentTurn.isEmpty()?6500:1800);
    }};
    @Override public void onBackPressed(){
        if(sending)return;
        if(drawer){shell.closeDrawer();return;}
        if(tab.equals(FILES)&&tools.up())return;
        if(tab.equals(CHAT)||(tab.equals(PCS)&&pc==null))super.onBackPressed();
        else go(shell.back());
    }
    Typeface font(String name){return Typeface.createFromAsset(getAssets(),"fonts/Inter-"+name+".ttf");}
    int dp(float n){return Math.round(n*getResources().getDisplayMetrics().density);}
    int dim(int n){return n<0?n:dp(n);}
    void pad(View v,int x,int y){v.setPadding(dp(x),dp(y),dp(x),dp(y));}
    GradientDrawable bg(int color,int radius,int stroke){
        GradientDrawable d=new GradientDrawable();
        d.setColor(color);d.setCornerRadius(dp(radius));
        if(stroke!=0)d.setStroke(Math.max(1,dp(.8f)),stroke);
        return d;
    }
    LinearLayout layout(boolean vertical){
        LinearLayout l=new LinearLayout(this);l.setOrientation(vertical?1:0);
        if(!vertical)l.setGravity(Gravity.CENTER_VERTICAL);
        return l;
    }
    LinearLayout col(){return layout(true);}
    LinearLayout row(){return layout(false);}
    <T extends View> T put(LinearLayout box,T v,int w,int h,float weight){
        box.addView(v,new LinearLayout.LayoutParams(dim(w),dim(h),weight));return v;
    }
    <T extends View> T add(LinearLayout box,T v){return put(box,v,box.getOrientation()==1?F:W,W,0);}
    <T extends View> T flex(LinearLayout box,T v){return put(box,v,box.getOrientation()==1?F:0,box.getOrientation()==1?0:W,1);}
    void gap(LinearLayout box,int n){put(box,new Space(this),n,n,0);}
    TextView label(String s,int size,int color,Typeface font){
        TextView t=new TextView(this);t.setTypeface(font);t.setTextColor(color);t.setText(s);t.setTextSize(size);
        t.setIncludeFontPadding(false);t.setLineSpacing(dp(2),1);return t;
    }
    TextView text(String s){return label(s,16,WHITE,bold);}
    TextView muted(String s){return label(s,14,MUTED,normal);}
    TextView one(TextView t){t.setSingleLine();t.setEllipsize(TextUtils.TruncateAt.END);return t;}
    TextView center(TextView t){t.setGravity(C);return t;}
    void tap(View v,String desc,Runnable action){
        v.setContentDescription(desc);v.setFocusable(true);v.setClickable(true);
        if(v.getBackground() instanceof GradientDrawable){
            v.setBackground(new RippleDrawable(android.content.res.ColorStateList.valueOf(0x30ffffff),v.getBackground(),null));
        }
        v.setOnClickListener(b->action.run());
    }
    ImageView glyph(String id,int color,int size){
        ImageView v=new ImageView(this);
        v.setImageResource(getResources().getIdentifier("ic_"+id,"drawable",getPackageName()));
        v.setColorFilter(color);v.setScaleType(ImageView.ScaleType.FIT_CENTER);
        v.setMinimumWidth(dp(size));v.setMinimumHeight(dp(size));return v;
    }
    ImageView button(String id,String desc,int color,int back,Runnable a){
        ImageView v=glyph(id,color,44);pad(v,10,10);v.setBackground(bg(back,32,0));tap(v,desc,a);return v;
    }
    void ico(LinearLayout box,String id,int color,int size){put(box,glyph(id,color,size),size,size,0);}
    void btn(LinearLayout box,String id,String desc,Runnable a){put(box,button(id,desc,WHITE,0,a),44,44,0);}
    TextView chip(String s,boolean selected,Runnable a){
        TextView v=center(label(s,15,selected?BG:WHITE,bold));pad(v,15,10);v.setMinHeight(dp(42));
        v.setBackground(bg(selected?WHITE:0xff171717,28,selected?WHITE:LINE));tap(v,s,a);return v;
    }
    LinearLayout item(String id,String name,String sub,Runnable a){
        LinearLayout l=row();l.setBackground(bg(PANEL,18,0));pad(l,15,16);
        if(!id.isEmpty()){ico(l,id,MUTED,23);gap(l,13);}
        LinearLayout words=flex(l,col());add(words,text(name));
        if(!sub.isEmpty()){gap(words,4);add(words,muted(sub));}
        if(a!=null){gap(l,6);ico(l,"next",SUB,17);tap(l,name,a);}
        return l;
    }
    LinearLayout strip(LinearLayout parent){
        HorizontalScrollView s=add(parent,new HorizontalScrollView(this));
        s.setHorizontalScrollBarEnabled(false);s.setClipToPadding(false);
        LinearLayout l=row();s.addView(l);return l;
    }
    void heading(String s){gap(main,24);add(main,label(s,17,MUTED,bold));gap(main,10);}
    void notifyUser(String s){Toast.makeText(this,s,Toast.LENGTH_LONG).show();}
    static JSONObject obj(String... kv){
        JSONObject o=new JSONObject();try{for(int i=0;i<kv.length;i+=2)o.put(kv[i],kv[i+1]);}catch(Exception e){throw new IllegalArgumentException(e);}
        return o;
    }
    static String val(JSONObject o,String key){return o==null||o.isNull(key)?"":o.optString(key);}
    static List<JSONObject> list(JSONArray a){
        List<JSONObject> l=new ArrayList<>();
        if(a!=null)for(int i=0;i<a.length();i++)if(a.optJSONObject(i)!=null)l.add(a.optJSONObject(i));
        return l;
    }
    List<JSONObject> rows(String name){return list(catalog.optJSONArray(name));}
    JSONObject find(String name,String id){
        for(JSONObject o:rows(name))if(val(o,"id").equals(id))return o;
        return null;
    }
    String name(){String n=val(find("agents",agent),"name");return n.isEmpty()?"Alvis":n;}
    String uid(){return UUID.randomUUID().toString();}
    String draftKey(){return project+"|"+tab+"|"+agent+"|"+chat;}
    void hideKeys(){((InputMethodManager)getSystemService(INPUT_METHOD_SERVICE)).hideSoftInputFromWindow(root.getWindowToken(),0);}
    void remember(){prefs.edit().putString("agent",agent).putString("chat",chat).apply();}
    void clearChat(){
        provider=model="";edit=false;checkpoint=null;turns=new JSONArray();currentTurn="";queued=0;older=false;chat="";guides=waits=false;steering=new JSONArray();
    }
    void go(String route){
        if(sending){notifyUser("Aguarde o envio.");return;}
        shell.entering(route);
        if(route.equals(DETAIL))accessTab=false;
        if(!tab.equals(route))tools.reset();
        generation++;polling=false;drawer=false;hideKeys();tab=route;query="";category="Todos";
        render();
        if(route.equals(NOTEBOOK))return;
        if(route.equals(PCS)&&account!=null&&account.state!=null){
            devices();return;
        }
        if(pc!=null&&!route.equals(PAIR)){
            if(isTool())loadTool();else refresh();
        }
    }
    boolean isTool(){return tab.equals(NOTES)||tab.equals(FILES)||tab.equals(AUTO);}
    void loadTool(){tools.load();}
    void render(){
        boolean typing=composer!=null&&composer.hasFocus()&&draftKey().equals(composer.getTag());
        int selection=typing?composer.getSelectionStart():-1;
        shell.reset();drawer=false;composer=null;messages=null;
        if(tab.equals(PAIR)||(tab.equals(PCS)&&account!=null&&account.door!=null))getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        else getWindow().clearFlags(WindowManager.LayoutParams.FLAG_SECURE);
        root.removeAllViews();
        boolean connected=pc!=null&&!tab.equals(PAIR);
        boolean rail=wide()&&connected;
        LinearLayout frame=row();root.addView(frame,new FrameLayout.LayoutParams(F,F));
        if(rail){
            ScrollView side=put(frame,new ScrollView(this),194,F,0);side.setBackgroundColor(0xff111110);
            LinearLayout railBody=col();side.addView(railBody);shell.rail(railBody);
        }
        page=put(frame,col(),0,F,1);
        shell.header(add(page,row()));
        shownScreen=ScreenShare.destination;
        if(!shownScreen.isEmpty())add(page,chip("Parar transmissão para "+shownScreen,false,()->{ScreenShare.stop(this);render();}));
        scroll=flex(page,new ScrollView(this));scroll.setVerticalScrollBarEnabled(false);
        main=col();pad(main,16,8);scroll.addView(main);
        footer=add(page,col());pad(footer,16,6);
        if(!error.isEmpty() && !tab.equals(PAIR)){
            TextView warning=add(main,label(error+"  •  Sessões",14,ORANGE,medium));
            pad(warning,2,10);tap(warning,"Sessões",()->go(PCS));
        }
        switch(tab){
            case NOTEBOOK: new NotebookPage(this).open();break;
            case HOME: home();break;
            case MORE: more();break;
            case FILES:case AUTO:case NOTES:tools.show();break;
            case CHAT: chatPage();break;
            case TASK: tasks();break;
            case MAKE: make();break;
            case APPS: apps();break;
            case PCS: sessions();break;
            case DETAIL: details();break;
            case AGENTS: agents();break;
            case PAIR: pairing();break;
        }
        gap(main,12);
        if(footer.getChildCount()==0)footer.setVisibility(View.GONE);
        if(!rail)shell.navigation(page);
        if(typing&&composer!=null){
            composer.requestFocus();
            if(selection>=0)composer.setSelection(Math.min(selection,composer.length()));
        }
        page.setAlpha(.74f);page.animate().alpha(1).setDuration(145).start();
    }
    boolean wide(){return getResources().getConfiguration().screenWidthDp>=720;}
    @Override public void onConfigurationChanged(android.content.res.Configuration c){
        super.onConfigurationChanged(c);render();
    }
    void projects(){
        if(pc==null){go(PCS);return;}
        List<JSONObject> all=rows("projects");
        if(all.size()<=1){go(DETAIL);return;}
        String[] options=new String[all.size()];
        for(int i=0;i<all.size();i++)options[i]=val(all.get(i),"label");
        int current=-1;
        for(int i=0;i<all.size();i++)if(project.equals(val(all.get(i),"id")))current=i;
        shell.choices("Trocar projeto",options,current,index->{
            String next=val(all.get(index),"id");
            if(sending||project.equals(next))return;
            project=next;agent="";clearChat();catalog=new JSONObject();tools.reset();online=false;
            prefs.edit().remove("agent").remove("chat").apply();go(HOME);
        });
    }
    void shortcut(String icon,String title,String sub,Runnable action){
        add(main,item(icon,title,sub,action));gap(main,7);
    }
    void more(){
        if(online){
            shortcut("stack",val(catalog,"profile"),val(catalog,"project")+"  ·  Ver acesso e projetos",this::projects);
            shortcut("grid","Visão geral","Conversas e pendências do projeto",()->go(HOME));
            shortcut("bot",AGENTS,"Escolher, criar ou configurar",()->go(AGENTS));
        }
        shortcut("pc","Dispositivos e conta",online?val(catalog,"computer"):"Conectar ao PC",()->go(PCS));
        shortcut("edit",NOTEBOOK,"Escrever e revisar notas pessoais",()->go(NOTEBOOK));
        shortcut("book",NOTES,"Notas do Second Brain",()->go(NOTES));
        shortcut("folder",FILES,"Pasta do projeto e alterações Git",()->go(FILES));
        shortcut("clock",AUTO,"Rotinas dos agentes no computador",()->go(AUTO));
        shortcut("make",MAKE,"Modelos e criações recentes",()->go(MAKE));
        shortcut("grid",APPS,"Serviços dos agentes",()->go(APPS));
    }
    String status(JSONObject c){
        switch(val(c,"state")){
            case "needs_input":return "Aguardando você";
            case "running":case "starting":case "stopping":return "Em execução";
            case "completed":return "Concluída";
            case "succeeded":return "Resposta pronta";
            case "failed":return "Falhou";
            case "stopped":case "interrupted":case "skipped":return "Interrompida";
            default:return c.optBoolean("task")?"Aberta":"Conversa";
        }
    }
    void chatRow(JSONObject c){
        String title=val(c,"title"), who=val(find("agents",val(c,"agent_id")),"name");
        LinearLayout line=add(main,row());pad(line,8,11);line.setBackground(bg(0,10,0));
        ico(line,c.optBoolean("pinned")?"pin":c.optBoolean("task")?"tasks":"chat",val(c,"state").equals("needs_input")?ORANGE:MUTED,20);
        gap(line,12);LinearLayout body=flex(line,col());
        add(body,one(label(title,15,WHITE,medium)));gap(body,4);
        add(body,one(label(who+"  ·  "+status(c),13,MUTED,normal)));
        gap(line,8);ico(line,"next",SUB,15);tap(line,title,()->open(c));
        put(main,new View(this),F,1,0).setBackgroundColor(0xff363532);
    }
    List<JSONObject> sortedChats(){
        List<JSONObject> entries=rows("chats");
        entries.sort(Comparator.comparing((JSONObject o)->o.optBoolean("pinned")).thenComparing(o->val(o,"updated")).reversed());
        return entries;
    }
    void home(){
        if(pc!=null&&catalog.length()==0&&error.isEmpty()){
            gap(main,28);add(main,center(muted("Abrindo o projeto…")));return;
        }
        if(!online){
            shortcut("pc",pc==null?"Conectar ao computador":"Verificar conexão","Entre com a conta que você usa no PC.",()->go(PCS));return;
        }
        LinearLayout projectCard=add(main,col());projectCard.setBackground(bg(PANEL,17,LINE));pad(projectCard,16,16);
        LinearLayout top=add(projectCard,row());ico(top,"folder",ORANGE,20);gap(top,9);
        flex(top,one(label(val(catalog,"project"),21,WHITE,bold)));ico(top,"down",MUTED,18);
        gap(projectCard,8);add(projectCard,one(label(val(catalog,"computer")+"  ·  Conectado",13,GREEN,medium)));
        tap(projectCard,"Ver projetos",this::projects);
        List<JSONObject> chats=sortedChats();int open=0,pending=0;
        for(JSONObject c:chats){
            if(c.optBoolean("task")&&!val(c,"state").equals("completed"))open++;
            if(val(c,"state").equals("needs_input"))pending++;
        }
        gap(main,10);LinearLayout stats=add(main,row());
        stat(stats,rows("agents").size(),"Agentes",AGENTS);gap(stats,8);
        stat(stats,open,"Tarefas",TASK);gap(stats,8);stat(stats,pending,"Pendências",HOME);
        if(pending>0){
            heading("Aguardando você");
            for(JSONObject c:chats)if(val(c,"state").equals("needs_input"))chatRow(c);
        }
        heading("Acesso rápido");
        LinearLayout quick=strip(main);
        add(quick,chip("＋ Conversa",true,this::newChat));gap(quick,7);
        for(String route:new String[]{NOTEBOOK,NOTES,FILES,AUTO,MAKE}){add(quick,chip(route,false,()->go(route)));gap(quick,7);}
        gap(main,17);LinearLayout line=add(main,row());
        flex(line,text("Conversas"));btn(line,"search","Buscar conversa",()->ask("Buscar conversa",query,q->{query=q;render();}));
        if(!query.isEmpty())put(main,chip(query+" ×",false,()->{query="";render();}),W,W,0);
        int shown=0;
        for(JSONObject c:chats)if(matches(val(c,"title")+" "+val(find("agents",val(c,"agent_id")),"name"))){
            chatRow(c);shown++;
        }
        if(shown==0)add(main,muted(query.isEmpty()?"Escolha um agente para começar.":"Nenhuma conversa encontrada."));
    }
    void stat(LinearLayout parent,int n,String caption,String route){
        LinearLayout card=flex(parent,col());card.setBackground(bg(PANEL,13,0));pad(card,11,12);
        add(card,label(""+n,21,n>0&&route.equals(HOME)?ORANGE:WHITE,bold));gap(card,4);
        add(card,one(label(caption,12,MUTED,medium)));
        if(!route.equals(HOME))tap(card,caption,()->go(route));
    }
    void agents(){
        if(!online){shortcut("pc","Conectar computador","Seus agentes e conversas ficam no PC.",()->go(PCS));return;}
        LinearLayout toolsLine=add(main,row());flex(toolsLine,one(text(val(catalog,"project"))));
        btn(toolsLine,"search","Buscar agente",()->ask("Buscar agente",query,q->{query=q;render();}));
        if(catalog.optBoolean("manage"))btn(toolsLine,"plus","Criar agente",()->tools.editAgent(new JSONObject()));
        if(!query.isEmpty())put(main,chip(query+" ×",false,()->{query="";render();}),W,W,0);
        gap(main,8);
        for(JSONObject a:rows("agents")){
            String id=val(a,"id"),title=val(a,"name");
            if(!matches(title+" "+val(a,"provider")))continue;
            LinearLayout line=add(main,row());line.setBackground(bg(agent.equals(id)?0xff393836:PANEL,13,0));pad(line,10,7);
            LinearLayout pick=flex(line,row());pad(pick,2,7);ico(pick,"bot",ORANGE,23);gap(pick,11);
            LinearLayout body=flex(pick,col());add(body,one(text(title)));gap(body,4);
            int n=0;for(JSONObject c:rows("chats"))if(id.equals(val(c,"agent_id")))n++;
            add(body,one(muted(providerName(val(a,"provider"))+"  ·  "+n+(n==1?" chat":" chats"))));
            tap(pick,title,()->selectAgent(id,CHAT));
            btn(line,"more","Opções de "+title,()->agentMenu(a));gap(main,7);
        }
        if(rows("agents").isEmpty())add(main,muted("Crie um agente para começar."));
        if(!catalog.optBoolean("manage"))add(main,muted("Para configurar ou criar agentes, libere a gestão de projetos no PC."));
    }
    void chooseAgent(String route){
        if(!online||rows("agents").isEmpty()){go(AGENTS);return;}
        MobileShell.Sheet choices=shell.new Sheet("Escolher agente",val(catalog,"project"));
        for(JSONObject a:rows("agents")){
            String id=val(a,"id");
            choices.action(id.equals(agent)?"check":"bot",val(a,"name"),providerName(val(a,"provider")),()->selectAgent(id,route));
        }
        choices.action("edit","Gerenciar agentes","",()->go(AGENTS));choices.show();
    }
    void selectAgent(String id,String route){
        if(sending)return;
        if(!id.equals(agent)){
            clearChat();agent=id;
            for(JSONObject c:sortedChats())if(id.equals(val(c,"agent_id"))){chat=val(c,"id");break;}
        }
        remember();go(route);
    }
    void agentMenu(JSONObject a){
        String id=val(a,"id");
        MobileShell.Sheet menu=shell.new Sheet(val(a,"name"),val(catalog,"project"));
        menu.action("chat","Ver conversas","",()->{selectAgent(id,CHAT);drawer();});
        menu.action("plus","Nova conversa","",()->{selectAgent(id,CHAT);newChat();});
        menu.action("book","Contexto do agente","",()->tools.showContext(id));
        menu.action("tasks","Nova tarefa","",()->selectAgent(id,TASK));
        if(catalog.optBoolean("manage"))
            menu.action("edit","Configurar agente","",()->tools.read(obj("action","agent-settings","agent",id),tools::editAgent));
        menu.show();
    }
    void drawer(){shell.drawer();}
    void open(JSONObject c){
        if(sending)return;
        template="";clearChat();agent=val(c,"agent_id");chat=val(c,"id");remember();go(CHAT);
    }
    void newChat(){
        if(!ready())return;
        if(drawer)shell.closeDrawer();
        sendRequest(obj("action","new","agent",agent,"chat",uid()),r->{
            template="";clearChat();chat=val(r,"id");remember();go(CHAT);
        });
    }
    boolean ready(){
        if(!online){go(PCS);return false;}
        if(agent.isEmpty()){go(AGENTS);return false;}
        return !sending;
    }
    void chatPage(){
        messages=add(main,col());drawMessages(true);
        compose(false);
    }
    String when(String raw){
        Date time=new Date();
        if(!raw.isEmpty()){
            try{
                SimpleDateFormat fmt=new SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss",Locale.ROOT);
                fmt.setTimeZone(TimeZone.getTimeZone("UTC"));
                time=fmt.parse(raw);
            }catch(java.text.ParseException ignored){return raw;}
        }
        Locale pt=new Locale("pt","BR");
        SimpleDateFormat day=new SimpleDateFormat("yyyyMMdd",pt);
        String prefix=day.format(time).equals(day.format(new Date()))?"Hoje":new SimpleDateFormat("d MMM",pt).format(time);
        return prefix+"  "+new SimpleDateFormat("HH:mm",pt).format(time);
    }
    void quick(LinearLayout box,String caption,Runnable action){
        LinearLayout line=add(box,row());line.setMinimumHeight(dp(40));pad(line,13,8);
        line.setBackground(bg(0xff191918,22,LINE));ico(line,"reply",WHITE,16);gap(line,6);
        add(line,label(caption,14,WHITE,bold));tap(line,caption,action);gap(box,8);
    }
    void drawMessages(boolean last){
        if(messages==null)return;
        messages.removeAllViews();
        gap(messages,19);
        if(turns.length()==0){
            add(messages,center(label(when(""),12,MUTED,bold)));gap(messages,28);
            boolean loading=pc!=null&&!online&&error.isEmpty() || online&&!chat.isEmpty()&&find("chats",chat)==null;
            String welcome=loading?"Abrindo a conversa…":!online?"Conecte o computador para conversar com seus agentes e acompanhar as tarefas.":
                "O que vamos fazer em "+val(catalog,"project")+" hoje? Posso retomar o trabalho ou começar algo novo.";
            TextView greeting=add(messages,label(welcome,17,WHITE,medium));
            greeting.setLineSpacing(dp(4),1);greeting.setBackground(bg(0xff252525,20,0));pad(greeting,15,12);
            if(!loading){
                gap(messages,15);LinearLayout actions=strip(messages);
                if(!online){
                    quick(actions,"Conectar PC",()->go(PCS));quick(actions,"Explorar",()->go(MAKE));
                }else{
                    quick(actions,"Resumir projeto",()->suggest("Resuma o estado do projeto e os próximos passos."));
                    quick(actions,"Criar tarefa",()->go(TASK));
                    quick(actions,"Agentes",()->go(AGENTS));
                }
                gap(messages,26);TextView hint=add(messages,label("O Alvis usa IA e pode cometer erros.",13,SUB,medium));pad(hint,12,0);
            }
        }else{
            if(older){add(messages,chip("Mensagens anteriores",false,()->load(true,false)));gap(messages,12);}
            for(JSONObject turn:list(turns)){
                add(messages,center(label(when(val(turn,"created")),12,MUTED,medium)));
                gap(messages,10);bubble(val(turn,"prompt"),true);
                said(turn.optJSONArray("steers"));
                String answer=val(turn,"result"), state=val(turn,"state");
                if(answer.isEmpty())answer=val(turn,"partial");
                TextView meta=add(messages,label(providerName(val(turn,"provider"))+"  ·  "+(val(turn,"mode").equals("write")?"Edição":"Leitura"),12,MUTED,medium));
                pad(meta,6,5);
                if(!answer.isEmpty())bubble(answer,false);
                if(!list(turn.optJSONArray("questions")).isEmpty()){
                    for(JSONObject card:list(turn.optJSONArray("questions"))){
                        add(messages,item("reply",val(card,"kind").equals("approval")?"Revisar e responder":"Responder ao agente",
                            val(card.optJSONArray("questions").optJSONObject(0),"question"),()->answer(turn,card)));
                    }
                }else if(state.equals("needs_input"))bubble("Este pedido precisa de confirmação. Confira as permissões do celular no PC.",false);
                else if(Arrays.asList("failed","stopped","interrupted","skipped").contains(state)){
                    bubble(state.equals("failed")?"O agente não conseguiu concluir o pedido.":"A execução foi interrompida.",false);
                    if(turn==turns.optJSONObject(turns.length()-1)){
                        LinearLayout recovery=strip(messages);
                        quick(recovery,"Revisar pedido",()->{
                            if(composer!=null&&composer.length()>0){
                                notifyUser("Seu rascunho está no campo de mensagem. Guarde-o antes de recuperar o pedido.");
                                return;
                            }
                            suggest(val(turn,"prompt"));
                        });
                        quick(recovery,"Trocar modelo",this::chooseModel);
                    }
                }else if(!state.equals("succeeded")){
                    LinearLayout progress=add(messages,row());flex(progress,muted("Agente trabalhando…"));
                    if(turn.optBoolean("mobile")||catalog.optBoolean("manage"))btn(progress,"stop","Interromper",()->stopTurn(val(turn,"id")));
                }
                gap(messages,8);
            }
        }
        if(steering.length()>0){said(steering);add(messages,muted("A caminho: o agente lê no próximo passo"));gap(messages,8);}
        if(queued>0)add(messages,muted("Na fila deste chat · "+queued));
        if(last)scroll.post(()->scroll.scrollTo(0,main.getHeight()));
    }
    // What was said while the agent worked.
    void said(JSONArray words){
        if(words!=null)for(int j=0;j<words.length();j++)bubble(words.optString(j),true);
    }
    // Another model is another request, so it waits for its turn.
    boolean joins(){return guides&&!waits&&provider.isEmpty()&&!chat.isEmpty();}
    boolean editing(){
        JSONObject last=turns.optJSONObject(turns.length()-1);
        return last!=null&&val(last,"mode").equals("write");
    }
    void showGuide(){
        if(guide==null)return;
        guide.setVisibility(guides&&provider.isEmpty()?View.VISIBLE:View.GONE);
        guide.setText(waits?"Vai esperar na fila  ▾":editing()?"Chega ao agente durante a edição  ▾":"Chega ao agente durante o trabalho  ▾");
        guide.setTextColor(joins()&&editing()?ORANGE:MUTED);
    }
    void bubble(String s,boolean mine){
        LinearLayout line=add(messages,row());line.setGravity(mine?Gravity.RIGHT:Gravity.LEFT);
        TextView t=label(s,16,WHITE,normal);t.setTextIsSelectable(true);t.setLineSpacing(dp(4),1);
        t.setBackground(bg(mine?0xff512f26:0xff242423,20,0));pad(t,15,12);
        if(mine)gap(line,36);
        add(line,t);gap(messages,13);
    }
    EditText input(String hint){
        EditText t=new EditText(this);t.setTextSize(16);t.setTypeface(medium);t.setTextColor(WHITE);t.setHintTextColor(SUB);
        t.setHint(hint);t.setBackground(null);pad(t,4,6);t.setMaxLines(5);t.setMinHeight(dp(42));return t;
    }
    void watch(EditText edit,Consumer<String> cb){
        edit.addTextChangedListener(new TextWatcher(){
            public void beforeTextChanged(CharSequence s,int a,int b,int c){}
            public void onTextChanged(CharSequence s,int a,int b,int c){cb.accept(s.toString());}
            public void afterTextChanged(Editable s){}
        });
    }
    static void set(JSONObject data,String key,Object value){
        try{data.put(key,value);}catch(JSONException e){throw new IllegalArgumentException(e);}
    }
    JSONObject scoped(JSONObject request){if(!project.isEmpty())set(request,"project",project);return request;}
    static String providerName(String code){return code.equals("codex")?"Codex":code.equals("claude")?"Claude":code;}
    void chooseModel(){
        MobileShell.Sheet sheet=shell.new Sheet("Modelo da conversa",modelLabel());
        sheet.action("bot","Padrão de "+name(),"",()->{provider=model="";render();});
        for(JSONObject ai:rows("ais")){
            String key=val(ai,"provider");
            sheet.action("stack",providerName(key)+" · padrão","",()->{provider=key;model="";render();});
            for(JSONObject entry:list(ai.optJSONArray("models"))){
                String id=val(entry,"id");
                sheet.action(provider.equals(key)&&model.equals(id)?"check":"box",providerName(key)+" · "+val(entry,"name"),
                    "",()->{provider=key;model=id;render();});
            }
        }
        sheet.show();
    }
    String modelLabel(){
        String key=provider.isEmpty()?val(find("agents",agent),"provider"):provider;
        String id=provider.isEmpty()?val(find("agents",agent),"model"):model;
        String display=id;
        for(JSONObject ai:rows("ais"))if(val(ai,"provider").equals(key))
            for(JSONObject m:list(ai.optJSONArray("models")))if(val(m,"id").equals(id))display=val(m,"name");
        return providerName(key)+(display.isEmpty()?"":" · "+display);
    }
    void choosePermission(){
        if(!catalog.optBoolean("write")){notifyUser("No PC, abra Conta → Permissões deste celular e marque Editar arquivos.");return;}
        MobileShell.Sheet sheet=shell.new Sheet("Próximo pedido",val(catalog,"project"));
        sheet.action(edit?"folder":"check","Somente leitura","Consultar arquivos sem alterar o projeto",()->{edit=false;render();});
        sheet.action(edit?"check":"edit","Permitir edição","O agente poderá alterar os arquivos neste pedido",()->{edit=true;render();});
        sheet.show();
    }
    void summary(){
        StringBuilder body=new StringBuilder();
        String[] keys={"objective","decisions","files","checks","pending"}, titles={"Objetivo","Decisões","Arquivos","Verificações","Próximos passos"};
        for(int n=0;n<keys.length;n++)if(!val(checkpoint,keys[n]).isEmpty())body.append(titles[n]).append("\n").append(val(checkpoint,keys[n])).append("\n\n");
        tools.document("Resumo da conversa",body.length()==0?"Sem resumo disponível.":body.toString());
    }
    void chatMenu(){
        if(!ready())return;
        JSONObject c=find("chats",chat);
        MobileShell.Sheet sheet=shell.new Sheet(c==null?name():val(c,"title"),name()+"  ·  "+val(catalog,"project"));
        sheet.action("bot","Trocar modelo",modelLabel(),this::chooseModel);
        sheet.action("folder","Próximo pedido",edit?"Edição liberada":"Somente leitura",this::choosePermission);
        sheet.action("shuffle","Trocar de agente","",()->chooseAgent(CHAT));
        sheet.action("plus","Nova conversa","",this::newChat);
        if(c!=null)sheet.action("book","Resumo da conversa","",this::summary);
        if(catalog.optBoolean("manage")){
            sheet.action("stack","Contexto do agente","",()->tools.showContext(agent));
            if(c!=null){
                sheet.action("edit","Renomear conversa","",()->ask("Renomear conversa",val(c,"title"),title->sendRequest(obj("action","rename-chat","chat",chat,"title",title),r->go(CHAT))));
                sheet.action("pin",c.optBoolean("pinned")?"Desafixar":"Fixar conversa","",()->{
                    JSONObject req=obj("action","pin-chat","chat",chat);set(req,"pinned",!c.optBoolean("pinned"));sendRequest(req,r->go(CHAT));
                });
                if(c.optBoolean("task")){
                    boolean open=!val(c,"state").equals("completed");
                    sheet.action("tasks",open?"Concluir tarefa":"Reabrir tarefa","",()->{
                        JSONObject req=obj("action","task-status","chat",chat);set(req,"closed",open);sendRequest(req,r->go(CHAT));
                    });
                }
            }
        }
        sheet.show();
    }
    void answer(JSONObject turn,JSONObject card){
        LinearLayout box=col();
        List<EditText> fields=new ArrayList<>();
        List<JSONObject> qs=list(card.optJSONArray("questions"));
        boolean approval=val(card,"kind").equals("approval");
        for(JSONObject q:qs){
            TextView prompt=add(box,text(val(q,"question")));prompt.setTextIsSelectable(true);
            EditText t=sheetInput("Sua resposta");fields.add(t);
            JSONArray opts=q.optJSONArray("options");
            if(opts!=null)for(int j=0;j<opts.length();j++){
                String answer=opts.optString(j);gap(box,8);add(box,chip(answer,false,()->t.setText(answer)));
            }
            gap(box,8);add(box,t);if(approval){t.setFocusable(false);t.setHint("Escolha uma opção acima");}gap(box,12);
        }
        MobileShell.Sheet sheet=shell.new Sheet(approval?"Confirmar ação":"Responder ao agente","");
        add(sheet.options,box);
        sheet.buttons("Voltar","Enviar",()->{
            JSONObject answers=obj();
            for(int j=0;j<qs.size();j++){
                String answer=fields.get(j).getText().toString().trim();
                if(answer.isEmpty()){notifyUser("Responda a todas as perguntas.");return;}
                set(answers,val(qs.get(j),"id"),answer);
            }
            JSONObject req=obj("action","answer","chat",chat,"request",val(turn,"id"),"interaction",val(card,"id"));
            set(req,"answers",answers);sheet.dialog.dismiss();sendRequest(req,r->{accept(r);render();});
        });
        sheet.show();
    }
    void compose(boolean task){
        guide=null;
        if(!task){
            guide=add(footer,label("",13,MUTED,medium));pad(guide,10,9);
            tap(guide,"Mensagem enviada durante o trabalho",()->{
                MobileShell.Sheet sheet=shell.new Sheet("Durante o trabalho",name());
                sheet.action(waits?"reply":"check","Orientar o agente","Ele lê a mensagem no próximo passo, sem parar",()->{waits=false;showGuide();});
                sheet.action(waits?"check":"stack","Esperar na fila","A mensagem vira o próximo pedido",()->{waits=true;showGuide();});
                sheet.show();
            });
            showGuide();
        }
        if(edit||!provider.isEmpty()){
            LinearLayout info=add(footer,row());
            if(!provider.isEmpty()){
                TextView model=flex(info,one(label(modelLabel()+"  ▾",13,MUTED,medium)));
                pad(model,10,10);tap(model,"Trocar modelo",this::chooseModel);
            }else flex(info,new Space(this));
            if(edit){
                TextView mode=add(info,label("Edição neste pedido  ×",13,ORANGE,bold));pad(mode,9,10);
                tap(mode,"Voltar para leitura",()->{edit=false;render();});
            }
        }
        LinearLayout bar=add(footer,row());bar.setBackground(bg(0xff222221,28,edit?ORANGE:0));pad(bar,5,5);
        btn(bar,"plus","Modelo, permissões e opções",()->shell.composerMenu(task));
        final String key=draftKey();
        EditText field=flex(bar,input(task?"Adicionar tarefa…":"Mensagem"));composer=field;field.setTag(key);
        field.setMaxLines(getResources().getConfiguration().screenHeightDp<500?2:5);
        field.setText(drafts.get(key));field.setSelection(field.length());
        ImageView mic=put(bar,button("mic","Ditar",WHITE,0,this::dictate),42,44,0);
        ImageView send=put(bar,button("arrow","Enviar",BG,WHITE,()->submit(task)),40,40,0);
        ImageView voice=put(bar,button(task?"mic":"wave","Ditar mensagem",BG,WHITE,this::dictate),40,40,0);
        gap(bar,3);
        Consumer<String> state=text->{
            boolean empty=text.trim().isEmpty();
            mic.setVisibility(empty?View.GONE:View.VISIBLE);
            send.setVisibility(empty?View.GONE:View.VISIBLE);
            voice.setVisibility(empty?View.VISIBLE:View.GONE);
        };
        state.accept(field.getText().toString());
        watch(field,s->{drafts.put(key,s);state.accept(s);});
    }
    void dictate(){
        Intent intent=new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH);
        intent.putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL,RecognizerIntent.LANGUAGE_MODEL_FREE_FORM);
        intent.putExtra(RecognizerIntent.EXTRA_LANGUAGE,"pt-BR");
        intent.putExtra(RecognizerIntent.EXTRA_PREFER_OFFLINE,true);
        voiceKey=draftKey();
        try{startActivityForResult(intent,2);}catch(ActivityNotFoundException e){notifyUser("Ditado indisponível neste aparelho.");}
    }
    ScreenShare.Offer offered;
    JSONObject pendingDevice;
    String shownScreen="";
    void sharePhone(JSONObject device){
        if(accountBusy || sending || offered!=null || !ScreenShare.destination.isEmpty())return;
        if(Build.VERSION.SDK_INT>=33 && checkSelfPermission(android.Manifest.permission.POST_NOTIFICATIONS)!=android.content.pm.PackageManager.PERMISSION_GRANTED){
            pendingDevice=device;
            requestPermissions(new String[]{android.Manifest.permission.POST_NOTIFICATIONS},41);
            return;
        }
        String pcId=val(device,"id");
        accountJob(()->{
            account.list();
            for(JSONObject fresh:list(account.computers))if(pcId.equals(val(fresh,"id"))&&account.ready(fresh)){
                CloudLink link=account.link(fresh);
                try{
                    JSONObject result=link.call(obj("action","phone-screen","op","ready"));
                    if(!result.optString("ticket").isEmpty())return result.put("pc",fresh);
                }catch(Exception ignored){}finally{link.close();}
                break;
            }
            throw new IOException("No PC, abra Dispositivos e clique em Ver tela ao lado deste celular. Depois tente novamente.");
        },response->{
            if(!active)return;
            try{
                JSONObject fresh=response.getJSONObject("pc");
                offered=new ScreenShare.Offer(account.link(fresh),response.getString("ticket"),val(fresh,"name"));
                startActivityForResult(getSystemService(android.media.projection.MediaProjectionManager.class).createScreenCaptureIntent(),42);
            }catch(Exception e){offered=null;notifyUser("Não foi possível abrir a permissão de tela.");}
        });
    }
    @Override public void onRequestPermissionsResult(int code,String[] permissions,int[] results){
        super.onRequestPermissionsResult(code,permissions,results);
        if(code==41){
            JSONObject device=pendingDevice;pendingDevice=null;
            if(device!=null && results.length>0 && results[0]==android.content.pm.PackageManager.PERMISSION_GRANTED)sharePhone(device);
            else notifyUser("Ative as notificações para ter o botão Parar durante a transmissão.");
        }
    }
    void startScreen(int status,Intent consent){
        ScreenShare.Offer approved=offered;offered=null;
        if(approved==null||status!=RESULT_OK||consent==null)return;
        ScreenShare.pending=approved;
        Intent service=new Intent(this,ScreenShare.class).putExtra("consent",consent);
        try{
            if(Build.VERSION.SDK_INT>=26)startForegroundService(service);else startService(service);
            ui.postDelayed(this::render,450);
        }catch(RuntimeException e){ScreenShare.pending=null;notifyUser("Não foi possível iniciar a transmissão.");}
    }
    protected void onActivityResult(int code,int status,Intent data){
        super.onActivityResult(code,status,data);
        if(code==42){startScreen(status,data);return;}
        if(status!=RESULT_OK||data==null)return;
        if(code==1)pair(data.getStringExtra("qr"));
        else if(code==2 && composer!=null && voiceKey.equals(draftKey())){
            ArrayList<String> words=data.getStringArrayListExtra(RecognizerIntent.EXTRA_RESULTS);
            if(words!=null&&!words.isEmpty())composer.append((composer.length()>0?" ":"")+words.get(0));
        }
    }
    void suggest(String s){
        if(!tab.equals(CHAT))go(CHAT);
        composer.setText(s);composer.setSelection(s.length());composer.requestFocus();
        composer.post(()->{if(composer!=null)((InputMethodManager)getSystemService(INPUT_METHOD_SERVICE)).showSoftInput(composer,InputMethodManager.SHOW_IMPLICIT);});
    }
    void submit(boolean task){
        String body=composer.getText().toString().trim();
        if(!online){notifyUser("Reconecte o computador para enviar. Seu texto fica neste projeto.");go(PCS);return;}
        if(!ready())return;
        if(body.isEmpty()){notifyUser("Escreva uma mensagem primeiro.");return;}
        if(body.length()>24000){notifyUser("Divida o texto em mensagens menores.");return;}
        String key=draftKey();
        boolean create=!task && chat.isEmpty();
        String thread=task||create?uid():chat;
        JSONObject req=obj("action",task?"task":"send","agent",agent,"chat",thread,"request",uid(),"prompt",body,"create",String.valueOf(create));
        if(!provider.isEmpty()){set(req,"provider",provider);set(req,"model",model);}
        boolean joined=!task&&joins();
        if(joined)set(req,"steer",true);
        if(edit||joined&&editing())set(req,"edit",true);
        hideKeys();
        sendRequest(req,r->{
            drafts.remove(key);
            if(!task&&!template.isEmpty())prefs.edit().putString("kind."+thread,template).apply();
            template="";edit=false;chat=thread;remember();accept(r);go(CHAT);
        });
    }
    void stopTurn(String id){
        sendRequest(obj("action","stop","chat",chat,"request",id),r->{accept(r);render();});
    }
    void tasks(){
        LinearLayout line=add(main,row());ico(line,"box",PINK,21);gap(line,8);
        flex(line,one(text(name())));ico(line,"down",WHITE,18);
        tap(line,"Escolher agente",()->chooseAgent(TASK));
        btn(line,"search","Buscar tarefas",()->ask("Buscar tarefas",query,q->{query=q;render();}));
        btn(line,"sort","Inverter ordem",()->{descending=!descending;render();});
        if(!query.isEmpty())add(main,chip("×  "+query,false,()->{query="";render();}));
        boolean hasTasks=false;
        for(JSONObject c:rows("chats"))if(c.optBoolean("task")){hasTasks=true;break;}
        if(hasTasks){
            LinearLayout filters=strip(main);
            for(String group:new String[]{"Todos","Abertas","Concluídas","Deste agente"}){
                add(filters,chip(group,category.equals(group),()->{category=group;render();}));gap(filters,6);
            }
        }
        gap(main,12);int count=0;
        List<JSONObject> all=rows("chats");if(!descending)Collections.reverse(all);
        for(JSONObject c:all)if(c.optBoolean("task")&&matches(val(c,"title"))){
            boolean closed=val(c,"state").equals("completed");
            if(category.equals("Abertas")&&closed||category.equals("Concluídas")&&!closed||
               category.equals("Deste agente")&&!val(c,"agent_id").equals(agent))continue;
            chatRow(c);count++;
        }
        if(count==0){
            LinearLayout empty=add(main,col());empty.setGravity(C);pad(empty,24,28);
            GradientDrawable d=bg(0,20,0);d.setStroke(dp(1),LINE,dp(8),dp(7));empty.setBackground(d);
            ico(empty,"flag",MUTED,52);gap(empty,14);
            add(empty,center(text(query.isEmpty()?"Nenhuma tarefa ainda":"Nenhuma tarefa encontrada")));gap(empty,6);
            add(empty,center(muted("As tarefas que você enviar para "+name()+" aparecem aqui.")));gap(empty,15);
            put(empty,chip("Adicionar tarefa",false,()->{if(ready())suggestTask();}),W,W,0);
        }
        compose(true);
    }
    void suggestTask(){
        composer.requestFocus();
        ((InputMethodManager)getSystemService(INPUT_METHOD_SERVICE)).showSoftInput(composer,InputMethodManager.SHOW_IMPLICIT);
    }
    EditText sheetInput(String hint){
        EditText t=input(hint);
        t.setBackground(bg(0xff111110,16,LINE));pad(t,14,12);t.setMinHeight(dp(48));
        t.setOnFocusChangeListener((v,focused)->v.setBackground(bg(0xff111110,16,focused?MUTED:LINE)));
        return t;
    }
    void ask(String name,String old,Consumer<String> cb){
        MobileShell.Sheet sheet=shell.new Sheet(name,"");
        boolean search=name.startsWith("Buscar");
        EditText t=add(sheet.options,sheetInput(search?"Digite para buscar…":name));
        t.setText(old);t.setSelection(t.length());t.setMaxLines(2);
        sheet.buttons("Cancelar",search?"Buscar":"Confirmar",()->{
            sheet.dialog.dismiss();cb.accept(t.getText().toString().trim());
        });
        sheet.show();t.requestFocus();
        t.post(()->((InputMethodManager)getSystemService(INPUT_METHOD_SERVICE)).showSoftInput(t,InputMethodManager.SHOW_IMPLICIT));
    }
    void make(){
        if(showHero){
            LinearLayout banner=add(main,col());banner.setBackground(bg(0xff24190c,20,0));pad(banner,12,9);
            LinearLayout top=add(banner,row());gap(top,4);flex(top,label("Apresentação",17,0xffffc28b,bold));
            btn(top,"close","Ocultar sugestão",()->{showHero=false;render();});
            gap(banner,13);add(banner,label("Transforme uma ideia em um roteiro de slides.",19,WHITE,bold));
            gap(banner,14);add(banner,chip("Criar com o agente  ↗",false,()->startTemplate(0)));gap(banner,5);
        }
        gap(main,22);add(main,label("Modelos",19,WHITE,bold));gap(main,10);
        LinearLayout cards=strip(main);
        int[] accents={0xffeba66f,0xff8bd381,0xffe18a73,0xff87b7f0};
        int[] fills={0xff392312,0xff17321a,0xff3b1a0e,0xff112b44};
        for(int i=1;i<=4;i++){
            int j=i%4;
            LinearLayout tile=put(cards,col(),164,W,0);tile.setBackground(bg(0xff191918,19,0));
            LinearLayout art=add(tile,col());pad(art,20,14);art.setBackground(bg(fills[j],18,0));
            LinearLayout paper=add(art,col());pad(paper,10,8);paper.setBackground(bg(0xff272726,10,LINE));
            for(int k=0;k<3;k++){
                LinearLayout strip=add(paper,row());
                put(strip,new View(this),9,9,0).setBackground(bg(accents[j],10,0));gap(strip,7);
                put(strip,new View(this),k==1?50:72,4,0).setBackground(bg(0xff696966,4,0));
                if(k!=2)gap(paper,7);
            }
            LinearLayout copy=add(tile,col());pad(copy,12,13);add(copy,text(TITLES[j]));gap(copy,7);
            add(copy,muted(BLURBS[j]));tap(tile,TITLES[j],()->startTemplate(j));gap(cards,9);
        }
        gap(main,18);LinearLayout row=add(main,row());flex(row,text("Criações recentes"));
        btn(row,"grid","Alternar visualização",()->{grid=!grid;render();});
        btn(row,"plus","Nova criação",()->startTemplate(3));
        int n=0;LinearLayout line=null;
        for(JSONObject c:rows("chats")){
            String kind=prefs.getString("kind."+val(c,"id"),"");
            if(!val(c,"agent_id").equals(agent)||kind.isEmpty())continue;
            if(!grid || n%2==0){line=add(main,row());gap(main,8);}
            else gap(line,7);
            flex(line,item(grid?"":"make",kind,val(c,"title"),()->open(c)));n++;
        }
        if(n==0)add(main,muted("Escolha um modelo para elaborar o primeiro rascunho com seu agente."));
    }
    void startTemplate(int i){
        ask(TITLES[i],"",topic->{
            if(topic.isEmpty()){notifyUser("Informe o tema da criação.");return;}
            if(!online){pendingDraft="";pendingCode=PROMPTS[i]+topic;template=TITLES[i];go(PCS);return;}
            beginCreation(TITLES[i],PROMPTS[i]+topic);
        });
    }
    void beginCreation(String kind,String prompt){
        clearChat();remember();template=kind;suggest(prompt);
    }
    ImageView logo(JSONObject a,int size){
        String file=val(a,"icon");
        if(!icons.containsKey(file))try(InputStream in=getAssets().open("icons/"+file)){
            icons.put(file,BitmapFactory.decodeStream(in));
        }catch(IOException ignored){}
        ImageView v=new ImageView(this);v.setImageBitmap(icons.get(file));v.setBackground(bg(WHITE,size/4,0));
        v.setScaleType(ImageView.ScaleType.FIT_CENTER);v.setClipToOutline(true);
        String id=val(a,"id");
        if(Arrays.asList("google-drive","gmail","google-agenda","notion","github","paypal","clickup","hugging-face","atlassian","airtable","ticktick","monday","fireflies","mercado-pago","manychat","wix","klaviyo").contains(id))pad(v,size/8,size/8);
        return v;
    }
    boolean linked(JSONObject a){
        JSONArray links=catalog.optJSONArray("connected");
        if(links!=null)for(int i=0;i<links.length();i++)if(links.optString(i).equals(val(a,"id")))return true;
        return false;
    }
    void connectionStep(LinearLayout instructions,int n,String title,String detail){
        if(n>1)gap(instructions,16);
        LinearLayout line=add(instructions,row());line.setGravity(Gravity.TOP);
        TextView number=put(line,center(label(String.valueOf(n),14,WHITE,bold)),28,28,0);
        number.setBackground(bg(0xff3b3b39,16,0));
        gap(line,12);
        LinearLayout copy=flex(line,col());
        add(copy,label(title,15,WHITE,bold));gap(copy,4);
        add(copy,muted(detail)).setLineSpacing(dp(3),1);
    }
    void service(JSONObject a){
        boolean yes=online&&linked(a);
        String name=val(a,"name");
        String status=yes?"Conectado no PC":online?"Não conectado":"Sem conexão com o PC";
        MobileShell.Sheet sheet=shell.new Sheet(name,status,logo(a,48),yes?GREEN:MUTED);
        sheet.message(val(a,"about"));gap(sheet.options,18);
        LinearLayout instructions=add(sheet.options,col());
        instructions.setBackground(bg(0xff262625,20,0));pad(instructions,16,16);
        if(yes){
            LinearLayout heading=add(instructions,row());ico(heading,"chat",GREEN,20);gap(heading,9);
            flex(heading,text("Usar na conversa"));gap(instructions,8);
            add(instructions,muted("Revise o pedido antes de enviar. O agente precisa de permissão para usar este serviço."));
        }else{
            connectionStep(instructions,1,"No computador","No Alvis, abra Configurações → Conectores. Selecione "+name+" e clique em Conectar.");
            String next=account!=null&&account.state!=null?"Toque em Verificar agora e selecione o computador.":
                pc!=null?"Toque em Verificar novamente para atualizar a conexão.":"Entre com a mesma conta do PC e selecione o computador.";
            connectionStep(instructions,2,"No celular",next);
        }
        sheet.buttons("Fechar",yes?"Preparar pedido":"Abrir sessões",()->{
            sheet.dialog.dismiss();
            if(yes)suggest(val(a,"ask"));else go(PCS);
        });
        sheet.show();
    }
    boolean matches(String body){return body.toLowerCase(Locale.ROOT).contains(query.trim().toLowerCase(Locale.ROOT));}
    void apps(){
        LinearLayout bar=add(main,row());flex(bar,label("Conectores",24,WHITE,bold));
        LinearLayout controls=add(bar,row());controls.setBackground(bg(0xff181817,25,LINE));pad(controls,4,0);
        btn(controls,paused?"play":"pause",paused?"Retomar":"Pausar",()->{paused=!paused;render();});
        put(controls,new View(this),1,21,0).setBackgroundColor(LINE);
        btn(controls,"shuffle","Embaralhar",()->{shuffle=random.nextInt(999);render();});
        gap(main,14);
        List<JSONObject> all=list(services);
        for(int i=0;i<3;i++){
            LinearLayout lane=strip(main);
            for(int j=0;j<10;j++){
                JSONObject a=all.get((shuffle+i*10+j)%all.size());
                LinearLayout chip=add(lane,row());chip.setBackground(bg(0xff1b1b1a,30,LINE));pad(chip,12,10);
                put(chip,logo(a,21),21,21,0);gap(chip,7);add(chip,label(val(a,"name"),14,WHITE,bold));
                tap(chip,val(a,"name"),()->service(a));gap(lane,8);
            }
            HorizontalScrollView laneScroll=(HorizontalScrollView)lane.getParent();
            int start=i*dp(52);
            laneScroll.post(()->{
                laneScroll.scrollTo(start,0);
                if(!paused && laneScroll.isAttachedToWindow()){
                    android.animation.ObjectAnimator anim=android.animation.ObjectAnimator.ofInt(laneScroll,"scrollX",start,start+dp(270));
                    anim.setDuration(21000);anim.setRepeatMode(2);anim.setRepeatCount(-1);anim.start();
                    laneScroll.setOnTouchListener((v,e)->{anim.cancel();return false;});
                    laneScroll.addOnAttachStateChangeListener(new View.OnAttachStateChangeListener(){
                        public void onViewAttachedToWindow(View v){}
                        public void onViewDetachedFromWindow(View v){anim.cancel();}
                    });
                }
            });
            gap(main,9);
        }
        gap(main,8);
        LinearLayout cats=strip(main);Set<String> groups=new LinkedHashSet<>(Arrays.asList("Todos","Conectados"));
        for(JSONObject a:all)groups.add(val(a,"category"));
        for(String group:groups){
            TextView c=add(cats,chip(group,group.equals(category),()->{category=group;render();}));gap(cats,6);
            if(group.equals(category))cats.post(()->((HorizontalScrollView)cats.getParent()).scrollTo(Math.max(0,c.getLeft()-dp(10)),0));
        }
        gap(main,17);
        LinearLayout results=add(main,col());
        Runnable fill=()->{
            results.removeAllViews();
            for(JSONObject a:all){
                boolean yes=online&&linked(a);
                if(!(category.equals("Todos")||category.equals(val(a,"category"))||category.equals("Conectados")&&yes))continue;
                if(!matches(val(a,"name")+" "+val(a,"about")))continue;
                LinearLayout line=add(results,row());pad(line,0,14);
                put(line,logo(a,40),40,40,0);gap(line,11);
                LinearLayout words=flex(line,col());add(words,text(val(a,"name")));gap(words,4);add(words,muted(val(a,"about")));
                gap(line,5);TextView state=add(line,chip(yes?"Usar":"Como ligar",false,()->service(a)));state.setTextSize(13);pad(state,10,6);
                tap(line,val(a,"name"),()->service(a));
                put(results,new View(this),F,1,0).setBackgroundColor(PANEL);
            }
            if(results.getChildCount()==0)add(results,muted(!online?"Conecte um computador para ver os serviços ativos.":"Nenhum serviço encontrado."));
        };
        fill.run();
        LinearLayout search=add(footer,row());pad(search,14,5);search.setBackground(bg(PILL,30,0));
        ico(search,"search",MUTED,19);gap(search,6);
        EditText filter=flex(search,input("Buscar entre "+services.length()+" conectores"));
        filter.setSingleLine();filter.setText(query);
        watch(filter,t->{query=t;fill.run();scroll.post(()->scroll.scrollTo(0,results.getTop()));});
    }
    boolean accountBusy;
    String loginHint="", loginEmail="";
    void accountJob(Request job,Consumer<JSONObject> done){
        if(accountBusy||sending)return;
        accountBusy=true;error="";render();
        io.execute(()->{
            try{
                JSONObject reply=job.work();
                ui.post(()->{
                    if(isDestroyed())return;
                    accountBusy=false;done.accept(reply);
                });
            }catch(Exception e){
                ui.post(()->{
                    if(isDestroyed())return;
                    accountBusy=false;
                    error=e.getClass()==IOException.class?e.getMessage():"Não foi possível consultar a conta. Verifique a internet.";
                    if(error==null)error="Tente novamente.";
                    render();
                });
            }
        });
    }
    void beginLogin(String email){
        loginEmail=email;
        if(!email.isEmpty()&&!android.util.Patterns.EMAIL_ADDRESS.matcher(email).matches()){
            notifyUser("Confira o endereço de e-mail.");return;
        }
        accountJob(()->obj("url",account.begin(email)),reply->{
            java.net.ServerSocket listener=account.door;
            String url=val(reply,"url");
            loginHint=url.isEmpty()?"Abra o link que enviamos a "+email+" neste celular e volte ao Alvis.":"Conclua o login no navegador e volte ao Alvis.";
            if(!url.isEmpty()){
                try{startActivity(new Intent(Intent.ACTION_VIEW,android.net.Uri.parse(url)));}
                catch(Exception e){account.cancel();loginHint="Instale um navegador ou entre por e-mail.";render();return;}
            }
            render();
            new Thread(()->{
                String result=null;
                try{result=account.callback(listener);}catch(Exception ignored){}
                final String code=result;
                ui.post(()->{
                    if(isDestroyed()||account.door!=listener)return;
                    account.cancel();
                    completeLogin(code,false);
                });
            },"OpusLogin").start();
        });
    }
    void completeLogin(String code,boolean numeric){
        accountJob(()->{account.finish(code,numeric);account.list();return obj();},r->{
            loginHint="";loginEmail="";deviceCheck=clock();render();
        });
    }
    String clock(){return new SimpleDateFormat("HH:mm",Locale.getDefault()).format(new Date());}
    void devices(){
        if(account==null||account.state==null)return;
        accountJob(()->{account.list();return obj();},r->{
            deviceCheck=clock();
            if(restoring&&pc==null&&tab.equals(PCS)){
                restoring=false;
                for(JSONObject row:list(account.computers))if(account.ready(row)&&
                    (account.user()+"|"+val(row,"id")).equals(prefs.getString("lastComputer",""))){
                    chooseComputer(row);return;
                }
            }
            render();if(pc!=null&&tab.equals(PCS))refresh();
        });
    }
    void chooseComputer(JSONObject row){
        if(accountBusy||sending)return;
        if(!account.ready(row)){
            notifyUser("Confira se o Alvis está aberto no computador e atualize a lista.");
            devices();return;
        }
        accountJob(()->{
            account.list();
            for(JSONObject fresh:list(account.computers)){
                if(val(row,"id").equals(val(fresh,"id"))&&account.ready(fresh))return fresh;
            }
            throw new IOException("O PC não está mais disponível para este celular.");
        },fresh->{
            try{
                CloudLink next=account.link(fresh);
                if(pc instanceof CloudLink)((CloudLink)pc).close();
                String identity=account.user()+"|"+val(fresh,"id");
                boolean same=identity.equals(prefs.getString("lastComputer",""));
                pc=next;project="";tools.reset();
                online=false;clearChat();catalog=new JSONObject();agent="";drafts.clear();
                prefs.edit().remove("connection").putString("lastComputer",identity).apply();
                if(!same){pendingDraft="";pendingCode="";prefs.edit().remove("agent").remove("chat").apply();}
                else {agent=prefs.getString("agent","");chat=prefs.getString("chat","");}
                go(CHAT);
            }catch(Exception e){error="Não foi possível validar o computador.";render();}
        });
    }
    void loginPanel(){
        gap(main,14);shell.brand(main,52);gap(main,14);add(main,label("Entrar no Alvis",24,WHITE,bold));gap(main,9);
        add(main,muted("Use a mesma conta do computador para encontrar seus agentes de qualquer lugar."));
        gap(main,22);
        if(!loginHint.isEmpty()){
            add(main,label(loginHint,16,WHITE,medium));gap(main,14);
            if(!loginEmail.isEmpty()&&account.door!=null){
                add(main,chip("Digitar código do e-mail",false,()->ask("Código do e-mail","",value->completeLogin(value.trim(),true))));
                gap(main,12);
            }
            add(main,chip("Voltar ao login",false,()->{account.cancel();loginHint="";error="";render();}));
            return;
        }
        add(main,chip("Continuar com Google",true,()->beginLogin("")));
        gap(main,21);add(main,muted("Ou receba um link por e-mail"));gap(main,9);
        EditText field=add(main,input("Seu e-mail"));
        field.setSingleLine();field.setInputType(InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_VARIATION_EMAIL_ADDRESS);
        field.setText(loginEmail);field.setBackground(bg(PANEL,18,LINE));pad(field,16,13);
        gap(main,12);
        add(main,chip("Enviar link de acesso",false,()->{
            String address=field.getText().toString().trim();
            if(address.isEmpty())notifyUser("Digite seu e-mail.");else beginLogin(address);
        }));
    }
    void sessions(){
        if(accountBusy){gap(main,16);add(main,muted("Consultando a conta…"));return;}
        if(online&&pc!=null)shortcut("plus","Nova conversa",name(),this::newChat);
        if(account!=null&&account.state!=null){
            heading("Dispositivos");
            add(main,muted("Para mostrar sua tela, abra Dispositivos no PC e clique em Ver tela ao lado deste celular."));
            List<JSONObject> computers=list(account.computers);
            if(computers.isEmpty())add(main,muted("Nenhum computador encontrado. Entre na mesma conta no Alvis do PC."));
            for(JSONObject row:computers){
                boolean available=account.ready(row);
                boolean selected=pc instanceof CloudLink&&(account.user()+"|"+val(row,"id")).equals(prefs.getString("lastComputer",""));
                String title=val(row,"name");
                String status=selected&&online?"Conectado  ·  "+val(catalog,"project"):available?"Disponível  ·  Abrir agentes":"Sem acesso ativo neste celular";
                LinearLayout machine=item("pc",title,status,()->{
                    if(selected&&online)go(DETAIL);else chooseComputer(row);
                });
                if(selected&&online)machine.setBackground(bg(PANEL,18,0xff62615d));
                add(main,machine);
                if(available && shownScreen.isEmpty()){
                    add(main,chip("Mostrar minha tela em "+title,false,()->shell.confirm("Compartilhar com "+title+"?",
                        "O computador poderá ver a tela até você parar. Notificações e dados pessoais podem ficar visíveis.",
                        "Cancelar","Continuar",()->sharePhone(row))));
                }
                gap(main,8);
            }
            LinearLayout check=add(main,row());pad(check,10,0);
            flex(check,one(label(deviceCheck.isEmpty()?"Computadores":"Verificado às "+deviceCheck,13,MUTED,medium)));
            TextView update=add(check,label("Verificar agora",14,BLUE,medium));pad(update,4,14);
            tap(update,"Verificar computadores novamente",this::devices);
            gap(main,12);
            if(pc!=null&&!(pc instanceof CloudLink))shortcut("pc",val(catalog,"computer"),"Rede local",()->go(DETAIL));
            shortcut("plus","Adicionar computador","Como conectar o Alvis",()->tools.document("Conectar computador",
                "1. Entre no Alvis do PC com a mesma conta do Android.\n\n2. Mantenha o Alvis aberto e tenha ao menos um agente com pasta de projeto.\n\n3. Aguarde alguns segundos, toque em Verificar agora e escolha o computador. Para editar arquivos ou usar as notas, abra Configurações → Conta no PC e toque em Permissões ao lado deste celular."));
            heading("Sua conta");
            LinearLayout accountCard=add(main,col());pad(accountCard,16,16);accountCard.setBackground(bg(PANEL,18,0));
            add(accountCard,one(label(account.address(),16,WHITE,medium)));gap(accountCard,6);
            add(accountCard,muted("Este celular  ·  "+account.phone().substring(0,8)));
            gap(main,13);put(main,chip("Sair da conta",false,()->{
                if(sending||accountBusy)return;
                shell.confirm("Sair do Alvis?","O acesso deste celular será encerrado.","Cancelar","Sair",()->{
                    ScreenShare.stop(this);resetConnection();
                    accountJob(()->{account.leave();return obj();},r->{loginEmail="";loginHint="";render();});
                });
            }),W,W,0);
        }else{
            if(pc==null&&account!=null)loginPanel();
            if(pc!=null){
                shortcut("pc",val(catalog,"computer"),online?val(catalog,"project"):"Verificar conexão",()->go(DETAIL));
                add(main,chip("Verificar novamente",false,this::refresh));
            }
            gap(main,26);shortcut("scan","Usar rede local","Alternativa sem conta",()->go(PAIR));
        }
        if(online&&pc!=null&&!rows("chats").isEmpty()){
            heading("Conversas recentes");
            for(JSONObject c:sortedChats())chatRow(c);
        }
    }
    void details(){
        LinearLayout info=add(main,col());info.setGravity(C);gap(info,14);ico(info,"pc",MUTED,34);gap(info,13);
        add(info,center(label(val(catalog,"computer"),21,WHITE,bold)));gap(info,9);
        add(info,center(label(online?"●   Conectado":"●   Indisponível",15,online?GREEN:MUTED,medium)));
        if(!lastCheck.isEmpty())add(info,center(muted("Verificado às "+lastCheck)));
        gap(main,20);
        if(rows("projects").size()>1)shortcut("folder",val(catalog,"project"),"Trocar projeto  ·  "+rows("projects").size()+" autorizados",this::projects);
        LinearLayout tabs=add(main,row());tabs.setBackground(bg(PANEL,14,LINE));pad(tabs,4,4);
        for(String caption:new String[]{"Trabalhar aqui","Acesso do Alvis"}){
            boolean permissions=caption.startsWith("Acesso");
            TextView t=put(tabs,center(label(caption,14,WHITE,medium)),0,46,1);
            t.setBackground(bg(accessTab==permissions?0xff454542:0,10,0));t.setSelected(accessTab==permissions);
            tap(t,caption,()->{accessTab=permissions;render();});
        }
        if(accessTab){
            heading("Permissões deste celular");
            shortcut("folder",val(catalog,"folder"),catalog.optBoolean("write")?"Edição permitida quando solicitada":"Somente leitura",null);
            shortcut("bot","Agentes e tarefas",catalog.optBoolean("manage")?"Gestão, arquivos e aprovações":"Conversas e pedidos",null);
            shortcut("book","Second Brain",catalog.optBoolean("notes")?"Leitura e edição do cofre":"Sem acesso às notas",null);
            gap(main,10);add(main,muted("No computador, abra Configurações → Conta → Permissões ao lado deste celular."));
        }else{
            heading(val(catalog,"project"));
            shortcut("bot","Agentes",rows("agents").size()+" neste projeto",()->go(AGENTS));
            shortcut("chat","Conversas",rows("chats").size()+" neste projeto",()->go(HOME));
            if(catalog.optBoolean("manage"))shortcut("folder","Arquivos",val(catalog,"folder"),()->go(FILES));
        }
        gap(main,22);put(main,chip("Desconectar",false,this::disconnect),W,W,0);
    }
    void pairing(){
        heading("Conectar com o computador");
        String[] steps={"Abra Conectar celular no PC e escolha Usar rede local.","Selecione o projeto e o endereço da sua rede Wi-Fi. Gere um QR de uso único.","Com o Android na mesma rede, escaneie o QR. Mantenha a janela do PC aberta."};
        int n=1;
        for(String step:steps){
            LinearLayout l=add(main,row());put(l,center(text(""+n++)),38,38,0).setBackground(bg(PILL,24,0));
            gap(l,12);flex(l,label(step,16,WHITE,normal));gap(main,20);
        }
        add(main,chip("Ler QR code",true,()->startActivityForResult(new Intent(this,Scan.class),1)));
        gap(main,10);add(main,chip("Colar código",false,()->ask("Código de conexão","",this::pair)));
        gap(main,17);add(main,muted("Use apenas o código da sua própria tela. Ele expira em 5 minutos."));
        if(!error.isEmpty()){gap(main,15);add(main,label(error,14,ORANGE,medium));}
    }
    static String problem(Exception e){
        if(e.getClass()==IOException.class && e.getMessage()!=null)return e.getMessage();
        return "Não foi possível falar com o PC. Confira a internet e o acesso em Sessões.";
    }
    interface Request { JSONObject work() throws Exception; }
    void request(Request action,boolean write,Consumer<JSONObject> done){
        int version=generation;
        if(write){sending=true;if(composer!=null)composer.setEnabled(false);}
        else polling=true;
        io.execute(()->{
            try{
                JSONObject result=action.work();
                ui.post(()->{
                    if(isDestroyed()||generation!=version)return;
                    if(write)sending=false;else polling=false;
                    error="";online=true;
                    lastCheck=new SimpleDateFormat("HH:mm",Locale.getDefault()).format(new Date());
                    done.accept(result);
                });
            }catch(Exception e){
                ui.post(()->{
                    if(isDestroyed()||generation!=version)return;
                    if(write)sending=false;else polling=false;
                    if(e instanceof IOException && e.getMessage()!=null && e.getMessage().startsWith("Sessão expirada")){
                        clearChat();catalog=new JSONObject();drafts.clear();pc=null;agent="";project="";tools.reset();prefs.edit().clear().apply();
                    }
                    if(e instanceof ActionError){
                        if(composer!=null)composer.setEnabled(true);
                        if(!write&&isTool())tools.failed(e.getMessage());
                        else if(!write&&tab.equals(AGENTS))notifyUser(e.getMessage());
                        else if(!write){online=false;error=e.getMessage();render();}
                        else notifyUser(e.getMessage());
                        return;
                    }
                    online=false;error=problem(e);render();
                });
            }
        });
    }
    void pair(String code){
        if(sending)return;
        generation++;polling=false;
        notifyUser("Conectando…");
        request(()->{
            Remote next=new Remote(code);
            next.token=next.call(obj("action","pair")).getString("token");
            return obj("code",next.code());
        },true,r->{
            Link old=pc;
            try{pc=new Remote(val(r,"code"));}catch(Exception e){notifyUser("Código inválido.");return;}
            if(old!=null)io.execute(()->{try{old.call(obj("action","disconnect"));}catch(Exception ignored){}});
            prefs.edit().remove("connection").remove("chat").remove("agent").apply();
            try{Session.save(prefs,(Remote)pc);}catch(Exception e){notifyUser("A conexão só ficará ativa enquanto o aplicativo estiver aberto.");}
            catalog=new JSONObject();clearChat();agent="";project="";tools.reset();drafts.clear();
            go(CHAT);
        });
    }
    void disconnect(){
        if(sending)return;
        resetConnection();
        go(PCS);
    }
    void resetConnection(){
        generation++;polling=false;
        Link old=pc;pc=null;online=false;agent="";project="";tools.reset();clearChat();prefs.edit().clear().apply();
        error="";catalog=new JSONObject();lastCheck="";drafts.clear();template="";pendingCode="";pendingDraft="";
        if(old!=null)io.execute(()->{try{old.call(obj("action","disconnect"));}catch(Exception ignored){}});
    }
    void refresh(){
        if(pc==null||sending||polling)return;
        Link link=pc;
        boolean reconnecting=!online;
        JSONObject req=scoped(obj("action","catalog"));
        request(()->link.call(req),false,r->{
            boolean changed=!r.toString().equals(catalog.toString())||reconnecting;
            catalog=r;project=val(catalog,"projectId");
            if(!catalog.optBoolean("write"))edit=false;
            if(find("agents",agent)==null){
                clearChat();
                agent=rows("agents").isEmpty()?"":val(rows("agents").get(0),"id");
            }
            if(find("chats",chat)==null&&!chat.isEmpty())clearChat();
            if(chat.isEmpty()&&!prefs.contains("chat")){
                for(JSONObject c:rows("chats"))if(agent.equals(val(c,"agent_id"))){chat=val(c,"id");break;}
            }
            remember();
            if(!pendingDraft.isEmpty()&&tab.equals(CHAT)){
                tab=pendingTab;pendingTab="";drafts.put(draftKey(),pendingDraft);pendingDraft="";
            }
            if(!pendingCode.isEmpty()&&tab.equals(CHAT)){
                String draft=pendingCode;pendingCode="";beginCreation(template,draft);return;
            }
            if(!drawer && (changed||tab.equals(PCS)||tab.equals(DETAIL)||tab.equals(CHAT)))render();
            if(tab.equals(CHAT)&&!chat.isEmpty())load(false,true);
        });
    }
    void sendRequest(JSONObject req,Consumer<JSONObject> done){
        if(pc==null||sending)return;
        Link link=pc;
        generation++;polling=false;
        scoped(req);notifyUser("Enviando…");
        request(()->{
            if(req.optString("action").equals("send")&&req.optBoolean("create")){
                link.call(obj("action","new","agent",req.getString("agent"),"chat",req.getString("chat"),"project",req.optString("project")));
            }
            return link.call(req);
        },true,done);
    }

    void accept(JSONObject r){
        checkpoint=r.optJSONObject("checkpoint");turns=r.optJSONArray("turns");if(turns==null)turns=new JSONArray();
        older=r.optBoolean("older");queued=r.optInt("queued");currentTurn="";
        guides=r.optBoolean("guides");steering=r.optJSONArray("steering");if(steering==null)steering=new JSONArray();
        if(!guides)waits=false;
        if(turns.length()>0){
            JSONObject last=turns.optJSONObject(turns.length()-1);
            if(Arrays.asList("starting","running","stopping").contains(val(last,"state")))currentTurn=val(last,"id");
        }
    }
    void load(boolean previous,boolean initial){
        if(pc==null||sending||polling||chat.isEmpty())return;
        Link link=pc;
        JSONObject req=obj("action","chat","chat",chat,"before",previous?val(turns.optJSONObject(0),"id"):"");
        scoped(req);request(()->link.call(req),false,r->{
            int y=scroll.getScrollY(),height=main.getHeight();
            boolean down=initial||height-y-scroll.getHeight()<dp(75);
            JSONArray incoming=r.optJSONArray("turns");
            if(incoming==null)return;
            if(previous){
                for(JSONObject t:list(turns))incoming.put(t);
            }else if(turns.length()>30 && incoming.length()>0){
                JSONArray combined=new JSONArray();
                for(JSONObject old:list(turns)){
                    if(val(old,"id").equals(val(incoming.optJSONObject(0),"id")))break;
                    combined.put(old);
                }
                for(JSONObject t:list(incoming))combined.put(t);
                try{r.put("turns",combined).put("older",older);}catch(JSONException ignored){}
            }
            if(!initial && !previous && turns.toString().equals(r.optJSONArray("turns").toString()) && queued==r.optInt("queued")
                && guides==r.optBoolean("guides") && steering.toString().equals(String.valueOf(r.optJSONArray("steering"))))return;
            accept(r);showGuide();drawMessages(!previous&&down);
            if(previous)scroll.post(()->scroll.scrollTo(0,y+main.getHeight()-height));
        });
    }
}
