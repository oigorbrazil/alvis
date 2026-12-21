package app.opusagent.mobile;

import org.json.*;
import javax.net.ssl.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.security.*;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;

final class ActionError extends IOException { ActionError(String message){super(message);} }

interface Link { JSONObject call(JSONObject request) throws Exception; }

final class Remote implements Link {
    final URL address;
    final SSLSocketFactory sockets;
    final String pin;
    String token;

    Remote(String code) throws Exception {
        if (!code.matches("https://[0-9.]{7,15}:[0-9]{1,5}/opus#[0-9a-f]{64}\\.[A-Za-z0-9_-]{43}"))
            throw new IOException("Código inválido. Leia o QR gerado pelo Alvis no PC.");
        String[] parts = code.split("#",2);
        address = new URL(parts[0]);
        InetAddress ip = InetAddress.getByName(address.getHost());
        byte[] b = ip.getAddress();
        if (!ip.getHostAddress().equals(address.getHost()) || address.getPort()>65535 ||
            !(ip.isSiteLocalAddress() || (b[0]==100 && (b[1]&192)==64)))
            throw new IOException("Use o endereço de uma rede privada.");
        pin = parts[1].substring(0,64);
        token = parts[1].substring(65);
        byte[] expected = new byte[32];
        for (int i=0;i<32;i++) expected[i]=(byte)Integer.parseInt(pin.substring(2*i,2*i+2),16);
        SSLContext ctx=SSLContext.getInstance("TLS");
        ctx.init(null, new TrustManager[]{new X509TrustManager(){
            public void checkServerTrusted(X509Certificate[] certs,String type) throws CertificateException {
                if (certs==null || certs.length!=1) throw new CertificateException();
                certs[0].checkValidity();
                try {
                    if (!MessageDigest.isEqual(expected,MessageDigest.getInstance("SHA-256").digest(certs[0].getEncoded())))
                        throw new CertificateException("Este computador mudou.");
                } catch (NoSuchAlgorithmException e) {throw new CertificateException(e);}
            }
            public void checkClientTrusted(X509Certificate[] c,String t) throws CertificateException {throw new CertificateException();}
            public X509Certificate[] getAcceptedIssuers(){return new X509Certificate[0];}
        }},null);
        sockets=ctx.getSocketFactory();
    }

    String code(){return address.toString()+"#"+pin+"."+token;}

    public JSONObject call(JSONObject data) throws Exception {
        HttpsURLConnection c=(HttpsURLConnection)address.openConnection(Proxy.NO_PROXY);
        c.setSSLSocketFactory(sockets);
        c.setInstanceFollowRedirects(false);
        c.setConnectTimeout(6000);
        c.setReadTimeout(30000);
        c.setRequestMethod("POST");
        c.setDoOutput(true);
        c.setRequestProperty("Content-Type","application/json");
        c.setRequestProperty("Authorization","Bearer "+token);
        try {
            byte[] output=data.toString().getBytes(StandardCharsets.UTF_8);
            c.setFixedLengthStreamingMode(output.length);
            try(OutputStream out=c.getOutputStream()){out.write(output);}
            int status=c.getResponseCode();
            if(status==401||status==410) throw new IOException("Sessão expirada. Gere outro QR no PC.");
            if(status!=200 && status!=409) throw new IOException("O computador não concluiu o pedido.");
            ByteArrayOutputStream bytes=new ByteArrayOutputStream();
            try(InputStream in=status==200?c.getInputStream():c.getErrorStream()){
                byte[] buf=new byte[8192];
                for(int n;(n=in.read(buf))!=-1;) {
                    if(bytes.size()+n>12000000) throw new IOException("Conversa grande demais. Abra no PC.");
                    bytes.write(buf,0,n);
                }
            }
            JSONObject result=new JSONObject(bytes.toString("UTF-8"));
            if(status==409) throw new ActionError(result.optString("error","Verifique o projeto no PC."));
            return result;
        } finally {c.disconnect();}
    }
}
