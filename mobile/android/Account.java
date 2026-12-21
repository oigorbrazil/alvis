package app.opusagent.mobile;

import android.content.SharedPreferences;
import android.os.Build;
import android.net.Uri;
import java.io.*;
import java.net.*;
import java.security.*;
import java.security.spec.*;
import java.util.*;
import org.json.*;
import static app.opusagent.mobile.CloudLink.*;

final class Account {
    final String url,key;
    final SharedPreferences prefs;
    volatile JSONObject state;
    volatile ServerSocket door;
    volatile String verifier,path,email;
    volatile JSONArray computers=new JSONArray();
    final String mark="|op1|";
    Account(JSONObject config,SharedPreferences prefs)throws Exception{
        this.prefs=prefs;
        url=config.getString("url").replaceAll("/+$","");
        key=config.getString("key");
        String saved=Session.readText(prefs,"account");
        if(saved!=null)state=new JSONObject(saved);
    }
    String phone(){return state.optString("device");}
    String user(){return state.optString("user");}
    String address(){return state.optString("email");}
    static String escape(String text)throws Exception{return URLEncoder.encode(text,"UTF-8");}
    String http(String route,String method,JSONObject data,boolean auth)throws Exception{
        if(auth&&state.getLong("until")<System.currentTimeMillis()+60000){
            String refreshed=http("/auth/v1/token?grant_type=refresh_token","POST",
                new JSONObject().put("refresh_token",state.getString("refresh")),false);
            keep(new JSONObject(refreshed));
        }
        HttpURLConnection h=(HttpURLConnection)new URL(url+route).openConnection();
        h.setInstanceFollowRedirects(false);
        h.setConnectTimeout(10000);h.setReadTimeout(13000);
        h.setRequestMethod(method);
        h.setRequestProperty("apikey",key);
        h.setRequestProperty("Content-Type","application/json");
        if(auth)h.setRequestProperty("Authorization","Bearer "+state.getString("access"));
        if(route.contains("on_conflict"))h.setRequestProperty("Prefer","resolution=merge-duplicates,return=minimal");
        try{
            if(data!=null){
                h.setDoOutput(true);
                try(OutputStream out=h.getOutputStream()){out.write(bytes(data.toString()));}
            }
            int status=h.getResponseCode();
            if(status==429)throw new IOException("Muitas tentativas. Aguarde ou use o Google.");
            if(status<200||status>=300){
                if(route.startsWith("/auth/v1/otp"))throw new IOException("Não foi possível enviar o link. Use a conta já criada no PC ou entre com Google.");
                if(status==401||route.contains("grant_type=refresh_token"))throw new IOException("Entre de novo na sua conta do Alvis.");
                throw new IOException("O Alvis não aceitou a solicitação. Confira a conta e tente novamente.");
            }
            try(InputStream in=h.getInputStream(); Scanner scan=new Scanner(in,"UTF-8").useDelimiter("\\A")){
                return scan.hasNext()?scan.next():"";
            }
        }finally{h.disconnect();}
    }
    synchronized void keep(JSONObject reply)throws Exception{
        JSONObject who=reply.getJSONObject("user");
        JSONObject saved=state==null?new JSONObject():new JSONObject(state.toString());
        if(!saved.has("device")){
            KeyPair pair=generate();
            saved.put("device",UUID.randomUUID().toString()).put("user",who.getString("id"))
                 .put("private",encode(pair.getPrivate().getEncoded())).put("public",encode(pair.getPublic().getEncoded()));
        }
        if(!saved.getString("user").equals(who.getString("id")))throw new IOException("A conta mudou. Entre novamente.");
        saved.put("email",who.getString("email")).put("refresh",reply.getString("refresh_token"))
             .put("access",reply.getString("access_token")).put("until",System.currentTimeMillis()+reply.getLong("expires_in")*1000);
        Session.saveText(prefs,"account",saved.toString());
        state=saved;
    }
    KeyPair keys()throws Exception{
        KeyFactory f=KeyFactory.getInstance("EC");
        return new KeyPair(f.generatePublic(new X509EncodedKeySpec(decode(state.getString("public")))),
            f.generatePrivate(new PKCS8EncodedKeySpec(decode(state.getString("private")))));
    }
    void cancel(){
        ServerSocket old=door;door=null;
        try{if(old!=null)old.close();}catch(Exception ignored){}
    }
    String begin(String address)throws Exception{
        cancel();
        email=address;
        door=new ServerSocket(0,3,InetAddress.getByName("127.0.0.1"));
        door.setSoTimeout(2000);
        path="/conta/"+UUID.randomUUID();
        String back=escape("http://127.0.0.1:"+door.getLocalPort()+path);
        byte[] seed=new byte[48];new SecureRandom().nextBytes(seed);
        verifier=encode(seed);
        String challenge=encode(MessageDigest.getInstance("SHA-256").digest(bytes(verifier))).replace("=","");
        if(email.isEmpty())return url+"/auth/v1/authorize?provider=google&prompt=select_account&redirect_to="+back+
            "&code_challenge="+challenge+"&code_challenge_method=s256";
        http("/auth/v1/otp?redirect_to="+back,"POST",new JSONObject().put("email",email)
            .put("create_user",false).put("code_challenge",challenge).put("code_challenge_method","s256"),false);
        return "";
    }
    String callback(ServerSocket listener)throws Exception{
        long until=System.currentTimeMillis()+600000;
        while(door==listener&&System.currentTimeMillis()<until){
            try(Socket s=listener.accept()){
                s.setSoTimeout(2500);
                BufferedReader in=new BufferedReader(new InputStreamReader(s.getInputStream()));
                String line=in.readLine();
                if(line==null||!line.startsWith("GET "+path+"?"))continue;
                Uri u=Uri.parse(line.split(" ")[1]);
                String code=u.getQueryParameter("code");
                String message=code==null?"Login cancelado.":"Volte ao Alvis para concluir o login.";
                s.getOutputStream().write(bytes("HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"+message));
                return code;
            }catch(SocketTimeoutException ignored){}
        }
        return null;
    }
    void finish(String code,boolean numeric)throws Exception{
        if(code==null)throw new IOException("Login cancelado ou expirado.");
        JSONObject data=numeric?new JSONObject().put("email",email).put("type","email").put("token",code):
            new JSONObject().put("auth_code",code).put("code_verifier",verifier);
        keep(new JSONObject(http(numeric?"/auth/v1/verify":"/auth/v1/token?grant_type=pkce","POST",data,false)));
        cancel();
        prefs.edit().putBoolean("pendingRegistration",true).apply();
    }
    void register()throws Exception{
        String name=Build.MODEL;
        if(name==null||name.trim().isEmpty())name="Android";
        http("/rest/v1/devices?on_conflict=id","POST",new JSONObject().put("id",phone()).put("name",name.substring(0,Math.min(name.length(),80)))
            .put("system","Android"+mark+point(keys().getPublic())),true);
    }
    void list()throws Exception{
        if(prefs.getBoolean("pendingRegistration",false)){
            register();prefs.edit().remove("pendingRegistration").apply();
        }
        JSONArray rows=new JSONArray(http("/rest/v1/devices?select=id,user_id,name,system,seen_at&order=seen_at.desc&user_id=eq."+escape(user()),"GET",null,true));
        JSONArray pcs=new JSONArray();
        boolean found=false;
        for(int i=0;i<rows.length();i++){
            JSONObject r=rows.getJSONObject(i);
            if(!user().equals(r.getString("user_id")))continue;
            String system=r.getString("system");
            if(phone().equals(r.getString("id")))found=system.equals("Android"+mark+point(keys().getPublic()));
            else if(!system.startsWith("Android"+mark))pcs.put(r);
        }
        if(!found)throw new IOException("Celular desvinculado. Saia e entre novamente.");
        computers=pcs;
    }
    boolean ready(JSONObject r){
        String sys=r.optString("system");
        if(!sys.contains(mark)||(!sys.contains("|auto"+mark)&&!sys.endsWith("|"+phone().substring(0,8))))return false;
        try{
            java.text.SimpleDateFormat f=new java.text.SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss",Locale.US);
            f.setTimeZone(TimeZone.getTimeZone("UTC"));
            return Math.abs(System.currentTimeMillis()-f.parse(r.getString("seen_at")).getTime())<90000;
        }catch(Exception e){return false;}
    }
    CloudLink link(JSONObject r)throws Exception{
        String system=r.getString("system");
        String peer=system.substring(system.indexOf(mark)+mark.length()).split("[|]")[0];
        return new CloudLink(url,key,user(),r.getString("id"),phone(),keys(),peer,()->{
            if(state==null)throw new IOException("Entre na conta para continuar.");
            if(state.getLong("until")<System.currentTimeMillis()+60000)list();
        });
    }
    void leave(){
        cancel();
        try{http("/rest/v1/devices?id=eq."+phone(),"DELETE",null,true);}catch(Exception ignored){}
        try{http("/auth/v1/logout?scope=local","POST",null,true);}catch(Exception ignored){}
        prefs.edit().remove("account").remove("pendingRegistration").apply();
        state=null;
        computers=new JSONArray();
    }
}
