package com.bglabs.erlik;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;

import java.nio.charset.StandardCharsets;
import java.security.KeyStore;

import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/**
 * (Bu dosya ASCII'dir: Gradle'in kaynak kodlamasindan bagimsiz derlensin.)
 * Kimlik bilgileri (hesap kimligi, kurulum sirri, yenileme jetonu) icin guvenli depo (F3-01). Degerler Android Keystore'da
 * uretilen ve cihazdan cikmayan bir AES-256 anahtariyla AES/GCM sifrelenir; sifreli metin uygulamanin ozel
 * SharedPreferences'inda durur. Anahtar yoksa (yedekten donen kayit, yeni cihaz) cozme hata verir; C# tarafi kaydi siler.
 * Unity tarafi: client/Assets/Scripts/Online/SecretStores.cs (AndroidKeystoreSecretStore).
 */
public final class ErlikSecretStore {
    private static final String KEYSTORE = "AndroidKeyStore";
    private static final String ALIAS = "erlik_secret_store_v1";
    private static final String PREFERENCES = "erlik_secure_v1";
    private static final String TRANSFORMATION = "AES/GCM/NoPadding";
    private static final int TAG_BITS = 128;

    private ErlikSecretStore() {
    }

    public static synchronized void put(Context context, String key, String value) throws Exception {
        Cipher cipher = Cipher.getInstance(TRANSFORMATION);
        cipher.init(Cipher.ENCRYPT_MODE, key());
        byte[] iv = cipher.getIV();
        byte[] sealed = cipher.doFinal(value.getBytes(StandardCharsets.UTF_8));
        String encoded = Base64.encodeToString(iv, Base64.NO_WRAP) + ":" + Base64.encodeToString(sealed, Base64.NO_WRAP);
        if (!preferences(context).edit().putString(key, encoded).commit()) {
            throw new IllegalStateException("Guvenli depoya yazilamadi: " + key);
        }
    }

    public static synchronized String get(Context context, String key) throws Exception {
        String encoded = preferences(context).getString(key, null);
        if (encoded == null) {
            return null;
        }

        int split = encoded.indexOf(':');
        if (split <= 0) {
            throw new IllegalStateException("Guvenli depodaki kayit bozuk: " + key);
        }

        byte[] iv = Base64.decode(encoded.substring(0, split), Base64.NO_WRAP);
        byte[] sealed = Base64.decode(encoded.substring(split + 1), Base64.NO_WRAP);
        Cipher cipher = Cipher.getInstance(TRANSFORMATION);
        cipher.init(Cipher.DECRYPT_MODE, key(), new GCMParameterSpec(TAG_BITS, iv));
        return new String(cipher.doFinal(sealed), StandardCharsets.UTF_8);
    }

    public static synchronized void delete(Context context, String key) {
        preferences(context).edit().remove(key).commit();
    }

    private static SharedPreferences preferences(Context context) {
        return context.getApplicationContext().getSharedPreferences(PREFERENCES, Context.MODE_PRIVATE);
    }

    private static SecretKey key() throws Exception {
        KeyStore store = KeyStore.getInstance(KEYSTORE);
        store.load(null);
        KeyStore.Entry entry = store.getEntry(ALIAS, null);
        if (entry instanceof KeyStore.SecretKeyEntry) {
            return ((KeyStore.SecretKeyEntry) entry).getSecretKey();
        }

        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, KEYSTORE);
        generator.init(new KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256)
                .build());
        return generator.generateKey();
    }
}
