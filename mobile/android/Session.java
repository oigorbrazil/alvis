package app.opusagent.mobile;

import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.security.KeyStore;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;
import java.nio.charset.StandardCharsets;

/** Account and local sessions are stored separately. No AI credentials leave the desktop. */
final class Session {
    private static SecretKey key() throws Exception {
        KeyStore store=KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        String alias="opus-pair";
        if(store.containsAlias(alias))return (SecretKey)store.getKey(alias,null);
        KeyGenerator generator=KeyGenerator.getInstance("AES","AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder(alias,KeyProperties.PURPOSE_ENCRYPT|KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
            .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return generator.generateKey();
    }
    static void save(SharedPreferences prefs,Remote remote) throws Exception {
        saveText(prefs,"connection",remote.code());
    }
    static void saveText(SharedPreferences prefs,String slot,String value) throws Exception {
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.ENCRYPT_MODE,key());
        byte[] data=cipher.doFinal(value.getBytes(StandardCharsets.UTF_8));
        prefs.edit().putString(slot,Base64.encodeToString(cipher.getIV(),Base64.NO_WRAP)
            +"."+Base64.encodeToString(data,Base64.NO_WRAP)).apply();
    }
    static Remote read(SharedPreferences prefs) throws Exception {
        String code=readText(prefs,"connection");
        return code==null?null:new Remote(code);
    }
    static String readText(SharedPreferences prefs,String slot) throws Exception {
        if(!prefs.contains(slot))return null;
        String[] parts=prefs.getString(slot,"").split("\\.",2);
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE,key(),new GCMParameterSpec(128,Base64.decode(parts[0],Base64.DEFAULT)));
        return new String(cipher.doFinal(Base64.decode(parts[1],Base64.DEFAULT)),StandardCharsets.UTF_8);
    }
}
