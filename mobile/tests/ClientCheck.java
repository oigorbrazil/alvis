package app.opusagent.mobile;

import org.json.JSONObject;
import java.util.UUID;
import java.util.Scanner;

public class ClientCheck {
    public static void main(String[] args) throws Exception {
        String code = new Scanner(System.in).nextLine();
        int hash = code.indexOf('#') + 1;
        Remote wrong = new Remote(code.substring(0,hash) + (code.charAt(hash)=='0'?"1":"0") + code.substring(hash+1));
        try {
            wrong.call(new JSONObject().put("action","pair"));
            throw new AssertionError("Wrong certificate accepted");
        } catch (javax.net.ssl.SSLException expected) {}
        Remote pc = new Remote(code);
        pc.token = pc.call(new JSONObject().put("action","pair")).getString("token");
        pc = new Remote(pc.code());
        JSONObject catalog = pc.call(new JSONObject().put("action","catalog"));
        String id = catalog.getJSONArray("agents").getJSONObject(0).getString("id");
        if(catalog.optBoolean("notes")){
            JSONObject req=new JSONObject().put("action","notebook");
            JSONObject first=pc.call(req.put("op","record").put("title","Revisão").put("text","- [ ] Conferir")
                .put("id",UUID.randomUUID().toString().replace("-","")+".md"));
            req.put("id",first.getString("id")).put("revision",first.getString("revision"));
            pc.call(req.put("op","update").put("text","- [x] Conferir").put("pinned",true));
            JSONObject read=pc.call(req.put("op","read"));
            if(!read.getBoolean("pinned")||!read.getString("text").equals("- [x] Conferir"))
                throw new AssertionError("Missing note edit");
            if(pc.call(req.put("op","list").put("query","revisao")).getInt("total")!=1)
                throw new AssertionError("Search failed");
            System.out.println("Notebook OK");
        }
        String chat = UUID.randomUUID().toString();
        pc.call(new JSONObject().put("action","new").put("chat",chat).put("agent",id));
        pc.call(new JSONObject().put("action","send").put("chat",chat)
            .put("request",UUID.randomUUID().toString()).put("prompt","test"));
        for(int i=0;i<35;i++){
            JSONObject data=pc.call(new JSONObject().put("action","chat").put("chat",chat));
            JSONObject turn=data.getJSONArray("turns").getJSONObject(0);
            if(!turn.optString("result","").isEmpty()){
                pc.call(new JSONObject().put("action","disconnect"));
                System.out.println("TLS, pair, catalog, chat, send, receive, disconnect OK");
                return;
            }
            Thread.sleep(200);
        }
        throw new AssertionError("Missing response");
    }
}
