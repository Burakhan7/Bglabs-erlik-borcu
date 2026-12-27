using System;
using System.Text;

namespace ErlikBorcu.Core.Hashing
{
    /// <summary>
    /// SHA-256 (FIPS 180-4), yalnızca tamsayı işlemleriyle. Platform kriptografisine (CryptoConfig, IL2CPP'de kod
    /// ayıklama) bağlı kalmadan .NET, Mono ve IL2CPP'de aynı sonucu verir; determinizm hash'leri (F1-09, F1-11) bunu kullanır.
    /// </summary>
    public static class Sha256
    {
        private static readonly uint[] K =
        {
            0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
            0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
            0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
            0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
            0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
            0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
            0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
            0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
        };

        /// <summary>UTF-8 metnin özeti, küçük harf onaltılık (64 hane).</summary>
        public static string HexOf(string text) => ToHex(Hash(Encoding.UTF8.GetBytes(text ?? throw new ArgumentNullException(nameof(text)))));

        public static byte[] Hash(byte[] data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            uint h0 = 0x6a09e667, h1 = 0xbb67ae85, h2 = 0x3c6ef372, h3 = 0xa54ff53a;
            uint h4 = 0x510e527f, h5 = 0x9b05688c, h6 = 0x1f83d9ab, h7 = 0x5be0cd19;

            // Doldurma: 0x80, sıfırlar, 64 bit büyük-uçlu bit uzunluğu; toplam 64'ün katı.
            var length = data.Length;
            var padded = new byte[((length + 8) / 64 + 1) * 64];
            Buffer.BlockCopy(data, 0, padded, 0, length);
            padded[length] = 0x80;
            var bits = (ulong)length * 8;
            for (var i = 0; i < 8; i++)
            {
                padded[padded.Length - 1 - i] = (byte)(bits >> (8 * i));
            }

            var w = new uint[64];
            for (var block = 0; block < padded.Length; block += 64)
            {
                for (var t = 0; t < 16; t++)
                {
                    var o = block + t * 4;
                    w[t] = ((uint)padded[o] << 24) | ((uint)padded[o + 1] << 16) | ((uint)padded[o + 2] << 8) | padded[o + 3];
                }

                for (var t = 16; t < 64; t++)
                {
                    var s0 = Rotr(w[t - 15], 7) ^ Rotr(w[t - 15], 18) ^ (w[t - 15] >> 3);
                    var s1 = Rotr(w[t - 2], 17) ^ Rotr(w[t - 2], 19) ^ (w[t - 2] >> 10);
                    w[t] = unchecked(w[t - 16] + s0 + w[t - 7] + s1);
                }

                uint a = h0, b = h1, c = h2, d = h3, e = h4, f = h5, g = h6, h = h7;
                for (var t = 0; t < 64; t++)
                {
                    var s1 = Rotr(e, 6) ^ Rotr(e, 11) ^ Rotr(e, 25);
                    var ch = (e & f) ^ (~e & g);
                    var temp1 = unchecked(h + s1 + ch + K[t] + w[t]);
                    var s0 = Rotr(a, 2) ^ Rotr(a, 13) ^ Rotr(a, 22);
                    var maj = (a & b) ^ (a & c) ^ (b & c);
                    var temp2 = unchecked(s0 + maj);
                    h = g;
                    g = f;
                    f = e;
                    e = unchecked(d + temp1);
                    d = c;
                    c = b;
                    b = a;
                    a = unchecked(temp1 + temp2);
                }

                unchecked
                {
                    h0 += a;
                    h1 += b;
                    h2 += c;
                    h3 += d;
                    h4 += e;
                    h5 += f;
                    h6 += g;
                    h7 += h;
                }
            }

            var digest = new byte[32];
            var words = new[] { h0, h1, h2, h3, h4, h5, h6, h7 };
            for (var i = 0; i < 8; i++)
            {
                digest[i * 4] = (byte)(words[i] >> 24);
                digest[i * 4 + 1] = (byte)(words[i] >> 16);
                digest[i * 4 + 2] = (byte)(words[i] >> 8);
                digest[i * 4 + 3] = (byte)words[i];
            }

            return digest;
        }

        private static uint Rotr(uint x, int n) => (x >> n) | (x << (32 - n));

        private static string ToHex(byte[] bytes)
        {
            const string digits = "0123456789abcdef";
            var chars = new char[bytes.Length * 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                chars[i * 2] = digits[bytes[i] >> 4];
                chars[i * 2 + 1] = digits[bytes[i] & 0xF];
            }

            return new string(chars);
        }
    }
}
