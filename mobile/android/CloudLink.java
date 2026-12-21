package app.opusagent.mobile;

import android.util.Base64;
import com.neovisionaries.ws.client.*;
import java.io.*;
import java.math.BigInteger;
import java.nio.charset.StandardCharsets;
import java.security.*;
import java.security.interfaces.ECPublicKey;
import java.security.spec.*;
import java.util.*;
import java.util.concurrent.*;
import java.util.zip.GZIPInputStream;
import javax.crypto.*;
import javax.crypto.spec.*;
import org.json.*;

/** Realtime is an untrusted transport. Only the two devices derive the session keys. */
final class CloudLink implements Link {
    static final int FLAGS=Base64.URL_SAFE|Base64.NO_WRAP;
    static String encode(byte[] bytes){return Base64.encodeToString(bytes,FLAGS);}
    static byte[] decode(String s){return Base64.decode(s,FLAGS);}
    static byte[] bytes(String text){return text.getBytes(StandardCharsets.UTF_8);}
    static byte[] mac(byte[] key,byte[] body)throws Exception{
        Mac h=Mac.getInstance("HmacSHA256");
        h.init(new SecretKeySpec(key,"HmacSHA256"));
        return h.doFinal(body);
    }
    static KeyPair generate()throws Exception{
        KeyPairGenerator g=KeyPairGenerator.getInstance("EC");
        g.initialize(new ECGenParameterSpec("secp256r1"));
        return g.generateKeyPair();
    }
    static String point(PublicKey key){
        ECPoint p=((ECPublicKey)key).getW();
        byte[] x=p.getAffineX().toByteArray(), compact=new byte[33];
        int n=Math.min(32,x.length);
        System.arraycopy(x,x.length-n,compact,33-n,n);
        compact[0]=(byte)(p.getAffineY().testBit(0)?3:2);
        return encode(compact);
    }
    static PublicKey expand(String s,ECParameterSpec params)throws Exception{
        byte[] compact=decode(s);
        if(compact.length!=33||(compact[0]!=2&&compact[0]!=3))throw new GeneralSecurityException();
        BigInteger x=new BigInteger(1,Arrays.copyOfRange(compact,1,33));
        EllipticCurve c=params.getCurve();
        BigInteger p=((ECFieldFp)c.getField()).getP();
        BigInteger y2=x.pow(3).add(c.getA().multiply(x)).add(c.getB()).mod(p);
        BigInteger y=y2.modPow(p.add(BigInteger.ONE).shiftRight(2),p);
        if(x.compareTo(p)>=0||!y.pow(2).mod(p).equals(y2))throw new GeneralSecurityException();
        if(y.testBit(0)!=(compact[0]==3))y=p.subtract(y);
        return KeyFactory.getInstance("EC").generatePublic(new ECPublicKeySpec(new ECPoint(x,y),params));
    }
    final String endpoint,topic;
    final SecretKeySpec sendKey,readKey;
    final SecureRandom random=new SecureRandom();
    final BlockingQueue<String> replies=new ArrayBlockingQueue<>(110);
    volatile WebSocket socket;
    long lastUse;
    interface Check {void verify() throws Exception;}
    final Check check;
    CloudLink(String url,String key,String user,String pc,String phone,KeyPair pair,String peer,Check check)throws Exception{
        this.check=check;
        endpoint="wss://"+url.substring(8)+"/realtime/v1/websocket?vsn=1.0.0&apikey="+key;
        KeyAgreement a=KeyAgreement.getInstance("ECDH");
        a.init(pair.getPrivate());
        a.doPhase(expand(peer,((ECPublicKey)pair.getPublic()).getParams()),true);
        byte[] prk=mac(bytes("opus-v1/"+user+"/"+pc+"/"+phone),a.generateSecret());
        StringBuilder channel=new StringBuilder("realtime:opus-");
        for(byte b:mac(prk,bytes("topic\001")))channel.append(String.format(Locale.US,"%02x",b&255));
        topic=channel.toString();
        sendKey=new SecretKeySpec(mac(prk,bytes("request\001")),"AES");
        readKey=new SecretKeySpec(mac(prk,bytes("reply\001")),"AES");
    }
    void close(){
        WebSocket old=socket;
        socket=null;
        if(old!=null)old.disconnect();
    }
    void emit(String event,JSONObject body,String ref)throws Exception{
        socket.sendText(new JSONObject().put("topic",topic).put("event",event).put("payload",body).put("ref",ref).toString());
    }
    JSONObject next(long end)throws Exception{
        String s=replies.poll(Math.max(0,end-System.nanoTime()),TimeUnit.NANOSECONDS);
        if(s==null||s.isEmpty())throw new IOException("O PC não respondeu. Confira o acesso em Sessões.");
        return new JSONObject(s);
    }
    void open()throws Exception{
        if(socket!=null&&socket.isOpen()&&System.nanoTime()-lastUse<TimeUnit.SECONDS.toNanos(25))return;
        close();
        replies.clear();
        socket=new WebSocketFactory().setConnectionTimeout(8500).createSocket(endpoint)
            .setMaxPayloadSize(230000).addListener(new WebSocketAdapter(){
                public void onTextMessage(WebSocket w,String s){if(socket==w)replies.offer(s);}
                public void onDisconnected(WebSocket w,WebSocketFrame a,WebSocketFrame b,boolean remote){
                    if(socket==w)replies.offer("");
                }
            });
        socket.connect();
        emit("phx_join",new JSONObject().put("config",new JSONObject().put("private",false)
            .put("broadcast",new JSONObject().put("self",false).put("ack",false))),"1");
        JSONObject ack=next(System.nanoTime()+TimeUnit.SECONDS.toNanos(10));
        if(!"phx_reply".equals(ack.optString("event"))||!"ok".equals(ack.getJSONObject("payload").optString("status")))
            throw new IOException("Não foi possível conectar ao serviço do Alvis.");
    }
    public synchronized JSONObject call(JSONObject data)throws Exception{
        if("disconnect".equals(data.optString("action"))){close();return new JSONObject();}
        try{
            check.verify();
            open();
            lastUse=System.nanoTime();
            String id=UUID.randomUUID().toString();
            byte[] raw=bytes(new JSONObject().put("id",id).put("time",System.currentTimeMillis()/1000)
                .put("body",data).toString());
            if(raw.length>125000)throw new IOException("Mensagem grande demais.");
            byte[] iv=new byte[12];
            random.nextBytes(iv);
            Cipher c=Cipher.getInstance("AES/GCM/NoPadding");
            c.init(Cipher.ENCRYPT_MODE,sendKey,new GCMParameterSpec(128,iv));
            ByteArrayOutputStream packet=new ByteArrayOutputStream();
            packet.write(iv);packet.write(c.doFinal(raw));
            socket.sendText("{\"event\":\"heartbeat\",\"topic\":\"phoenix\",\"ref\":\"2\",\"payload\":{}}");
            emit("broadcast",new JSONObject().put("type","broadcast").put("event","request")
                .put("payload",new JSONObject().put("data",encode(packet.toByteArray()))),"3");
            long end=System.nanoTime()+TimeUnit.SECONDS.toNanos(20);
            ByteArrayOutputStream response=new ByteArrayOutputStream();
            int length=-1;
            do{
                JSONObject msg=next(end);
                if(!topic.equals(msg.optString("topic"))||!"broadcast".equals(msg.optString("event")))continue;
                JSONObject part=msg.getJSONObject("payload").getJSONObject("payload");
                if(!id.equals(part.optString("id")))continue;
                int offset=part.getInt("offset"),total=part.getInt("total");
                if(offset!=response.size()||total<1||total>12100000||(length!=-1&&length!=total))throw new IOException();
                length=total;
                byte[] chunk=decode(part.getString("data"));
                c.init(Cipher.DECRYPT_MODE,readKey,new GCMParameterSpec(128,chunk,0,12));
                c.updateAAD(bytes(id+"/"+offset+"/"+total));
                response.write(c.doFinal(chunk,12,chunk.length-12));
                if(response.size()>length)throw new IOException();
            }while(response.size()!=length);
            ByteArrayOutputStream unpacked=new ByteArrayOutputStream();
            try(InputStream gzip=new GZIPInputStream(new ByteArrayInputStream(response.toByteArray()))){
                byte[] buf=new byte[8192];
                for(int n;(n=gzip.read(buf))!=-1;){
                    if(unpacked.size()+n>12000000)throw new IOException("Abra a conversa no PC.");
                    unpacked.write(buf,0,n);
                }
            }
            JSONObject result=new JSONObject(unpacked.toString("UTF-8"));
            if(result.has("error"))throw new ActionError(result.getString("error"));
            return result;
        }catch(Exception e){close();throw e;}
    }
}
