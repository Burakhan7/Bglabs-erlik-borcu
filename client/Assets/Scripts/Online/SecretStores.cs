using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using ErlikBorcu.Client.Net;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ErlikBorcu.Client.Online
{
    /// <summary>
    /// Kimlik deposunun platforma göre seçimi (hesap kimliği, kurulum sırrı, yenileme jetonu):
    /// <list type="bullet">
    /// <item>Android: Android Keystore'daki AES-GCM anahtarıyla şifreli (Assets/Plugins/Android/ErlikSecretStore.java).</item>
    /// <item>Windows (oyuncu ve editör): DPAPI, kullanıcı hesabına bağlı.</item>
    /// <item>Editör + Development ortamı, Windows dışı: düz dosya (yalnızca yerel Docker hesabı).</item>
    /// <item>Diğerleri: bellek; oturum uygulama kapanınca biter.</item>
    /// </list>
    /// </summary>
    public static class SecretStores
    {
        public static ISecretStore For(ServerEnvironment environment)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new AndroidKeystoreSecretStore();
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            return new DpapiSecretStore(Path.Combine(Application.persistentDataPath, "secure"));
#elif UNITY_EDITOR
            return environment.IsDevelopment
                ? (ISecretStore)new EditorPlainFileSecretStore(Path.Combine(Application.persistentDataPath, "dev-secrets.json"))
                : new MemorySecretStore();
#else
            return new MemorySecretStore();
#endif
        }
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    /// <summary>Android Keystore (Java eklentisi). Çözülemeyen kayıt (ör. yedekten dönmüş, anahtar yok) silinir ve yok sayılır.</summary>
    internal sealed class AndroidKeystoreSecretStore : ISecretStore
    {
        private const string JavaClass = "com.bglabs.erlik.ErlikSecretStore";

        public bool IsPersistent => true;

        public string Get(string key)
        {
            try
            {
                using (var store = new AndroidJavaClass(JavaClass))
                {
                    return store.CallStatic<string>("get", UnityEngine.Android.AndroidApplication.currentContext, key);
                }
            }
            catch (AndroidJavaException e)
            {
                Debug.LogWarning("Güvenli depo okunamadı (" + key + "), kayıt siliniyor: " + e.Message);
                Delete(key);
                return null;
            }
        }

        public void Set(string key, string value)
        {
            using (var store = new AndroidJavaClass(JavaClass))
            {
                store.CallStatic("put", UnityEngine.Android.AndroidApplication.currentContext, key, value);
            }
        }

        public void Delete(string key)
        {
            using (var store = new AndroidJavaClass(JavaClass))
            {
                store.CallStatic("delete", UnityEngine.Android.AndroidApplication.currentContext, key);
            }
        }
    }
#endif

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    /// <summary>
    /// Windows DPAPI (CryptProtectData, kullanıcı kapsamı, uygulamaya özgü ek entropi). Şifreli bayt dosyaları
    /// persistentDataPath/secure altında; başka bir Windows kullanıcısı ya da başka makine çözemez.
    /// </summary>
    internal sealed class DpapiSecretStore : ISecretStore
    {
        private const int UiForbidden = 0x1;
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("com.bglabs.blackanvil/erlik-secrets/v1");
        private readonly string _directory;

        public DpapiSecretStore(string directory)
        {
            _directory = directory;
        }

        public bool IsPersistent => true;

        public string Get(string key)
        {
            var path = PathOf(key);
            if (!File.Exists(path))
            {
                return null;
            }

            var plain = Unprotect(File.ReadAllBytes(path));
            if (plain == null)
            {
                Debug.LogWarning("Güvenli depo çözülemedi (" + key + "), kayıt siliniyor.");
                Delete(key);
                return null;
            }

            return Encoding.UTF8.GetString(plain);
        }

        public void Set(string key, string value)
        {
            Directory.CreateDirectory(_directory);
            var sealedBytes = Protect(Encoding.UTF8.GetBytes(value)) ?? throw new InvalidOperationException("DPAPI şifreleyemedi.");
            var path = PathOf(key);
            File.WriteAllBytes(path + ".tmp", sealedBytes);
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            File.Move(path + ".tmp", path);
        }

        public void Delete(string key)
        {
            var path = PathOf(key);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        private string PathOf(string key) => Path.Combine(_directory, key + ".bin");

        private static byte[] Protect(byte[] data) => Transform(data, true);

        private static byte[] Unprotect(byte[] data) => Transform(data, false);

        private static byte[] Transform(byte[] data, bool protect)
        {
            var input = Blob(data);
            var entropy = Blob(Entropy);
            var output = default(DataBlob);
            try
            {
                var ok = protect
                    ? CryptProtectData(ref input, null, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref output);
                if (!ok)
                {
                    return null;
                }

                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(input.Data);
                Marshal.FreeHGlobal(entropy.Data);
                if (output.Data != IntPtr.Zero)
                {
                    LocalFree(output.Data);
                }
            }
        }

        private static DataBlob Blob(byte[] bytes)
        {
            var blob = new DataBlob { Size = bytes.Length, Data = Marshal.AllocHGlobal(Math.Max(1, bytes.Length)) };
            Marshal.Copy(bytes, 0, blob.Data, bytes.Length);
            return blob;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            public int Size;
            public IntPtr Data;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref DataBlob dataIn, string description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt,
            int flags, ref DataBlob dataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(ref DataBlob dataIn, IntPtr description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt,
            int flags, ref DataBlob dataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);
    }
#endif

#if UNITY_EDITOR
    /// <summary>Düz dosya: yalnızca editörde ve yalnızca Development (yerel Docker) ortamının hesabı için.</summary>
    internal sealed class EditorPlainFileSecretStore : ISecretStore
    {
        private readonly string _path;

        public EditorPlainFileSecretStore(string path)
        {
            _path = path;
        }

        public bool IsPersistent => true;

        public string Get(string key) => Read().Value<string>(key);

        public void Set(string key, string value)
        {
            var values = Read();
            values[key] = value;
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            File.WriteAllText(_path, values.ToString());
        }

        public void Delete(string key)
        {
            var values = Read();
            if (values.Remove(key))
            {
                File.WriteAllText(_path, values.ToString());
            }
        }

        private JObject Read()
        {
            try
            {
                return File.Exists(_path) ? JObject.Parse(File.ReadAllText(_path)) : new JObject();
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return new JObject();
            }
        }
    }
#endif
}
