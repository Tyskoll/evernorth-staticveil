using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Evernorth.StaticVeil.Core
{
    public sealed class EncryptResult
    {
        public byte[] CipherBytes;
        public byte[] IV;
        public byte[] ISeed;
        public string GlyphCiphertext;
        public bool UsedPassphrase;
    }

    public static class Encrypt
    {
        public const int ISeedLength = 4096;
        public const int IvLength = 16;

        private static readonly char[] GlyphAlphabet = Build256GlyphAlphabet();
        private static readonly Dictionary<char, byte> GlyphToByteLookup = BuildReverseGlyphMap(GlyphAlphabet);

        public static EncryptResult EncryptPayload(string plaintext, string passphrase)
        {
            byte[] payloadBytes = Encoding.UTF8.GetBytes(plaintext ?? string.Empty);
            bool hasPassphrase = !string.IsNullOrEmpty(passphrase);

            byte[] iv = new byte[IvLength];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(iv);
            }

            byte[] iSeed;
            if (hasPassphrase)
            {
                iSeed = DeriveISeed(passphrase, iv);
            }
            else
            {
                iSeed = new byte[ISeedLength];
                using (var rng = RandomNumberGenerator.Create())
                {
                    rng.GetBytes(iSeed);
                }
            }

            byte[] cipherBytes = new byte[payloadBytes.Length];
            byte[] prev = (byte[])iv.Clone();

            for (int i = 0; i < payloadBytes.Length; i++)
            {
                int seedIdx = i % ISeedLength;
                int coordX = iSeed[seedIdx];
                int coordY = iSeed[(seedIdx + 1) % ISeedLength];
                int coordZ = iSeed[(seedIdx + 2) % ISeedLength];
                byte latticeMix = (byte)(((coordX * 31) ^ (coordY * 17) ^ (coordZ * 13) ^ iSeed[seedIdx]) & 0xFF);

                byte chained = (byte)(payloadBytes[i] ^ prev[i % IvLength] ^ latticeMix);
                cipherBytes[i] = chained;
                prev[i % IvLength] = chained;
            }

            var sb = new StringBuilder(cipherBytes.Length);
            for (int i = 0; i < cipherBytes.Length; i++)
            {
                sb.Append(GlyphAlphabet[cipherBytes[i]]);
            }

            return new EncryptResult
            {
                CipherBytes = cipherBytes,
                IV = iv,
                ISeed = iSeed,
                GlyphCiphertext = sb.ToString(),
                UsedPassphrase = hasPassphrase
            };
        }

        /// <summary>
        /// Derives a 256-bit key via PBKDF2-HMAC-SHA256 (1 block = 100,000 iterations)
        /// and expands it to 4,096 bytes using AES-256 CTR mode.
        /// </summary>
        public static byte[] DeriveISeed(string passphrase, byte[] iv)
        {
            byte[] key32;
            using (var kdf = new Rfc2898DeriveBytes(passphrase, iv, 100000, HashAlgorithmName.SHA256))
            {
                key32 = kdf.GetBytes(32);
            }

            byte[] iSeed = new byte[ISeedLength];
            using (var aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.None;
                aes.Key = key32;

                using (var encryptor = aes.CreateEncryptor())
                {
                    byte[] counterBlock = new byte[16];
                    if (iv != null && iv.Length > 0)
                    {
                        Buffer.BlockCopy(iv, 0, counterBlock, 0, Math.Min(iv.Length, 16));
                    }

                    byte[] keystreamBlock = new byte[16];
                    int blockCount = ISeedLength / 16;

                    for (int b = 0; b < blockCount; b++)
                    {
                        encryptor.TransformBlock(counterBlock, 0, 16, keystreamBlock, 0);
                        Buffer.BlockCopy(keystreamBlock, 0, iSeed, b * 16, 16);

                        for (int c = 15; c >= 0; c--)
                        {
                            if (++counterBlock[c] != 0) break;
                        }
                    }
                }
            }

            return iSeed;
        }

        public static string BytesToHex(byte[] data, int maxBytes = int.MaxValue)
        {
            if (data == null || data.Length == 0) return string.Empty;
            int count = Mathf.Min(data.Length, maxBytes);
            var sb = new StringBuilder(count * 2);
            for (int i = 0; i < count; i++)
            {
                sb.Append(data[i].ToString("x2"));
            }
            return sb.ToString();
        }

        public static byte[] HexToBytes(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return Array.Empty<byte>();
            string clean = hex.Trim();
            if (clean.Length % 2 != 0) clean = "0" + clean;
            byte[] result = new byte[clean.Length / 2];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = Convert.ToByte(clean.Substring(i * 2, 2), 16);
            }
            return result;
        }

        public static int TryGlyphToByte(char c)
        {
            return GlyphToByteLookup.TryGetValue(c, out byte value) ? value : -1;
        }

        private static char[] Build256GlyphAlphabet()
        {
            var chars = new char[256];
            int idx = 0;
            for (int cp = 0x0021; cp <= 0x007E && idx < 256; cp++)
            {
                if (cp == 0x007F) continue;
                chars[idx++] = (char)cp;
            }
            for (int cp = 0x00A1; cp <= 0x017F && idx < 256; cp++)
            {
                chars[idx++] = (char)cp;
            }
            for (int cp = 0x0391; cp <= 0x03FF && idx < 256; cp++)
            {
                chars[idx++] = (char)cp;
            }
            for (int cp = 0x25A0; cp <= 0x25FF && idx < 256; cp++)
            {
                chars[idx++] = (char)cp;
            }
            return chars;
        }

        private static Dictionary<char, byte> BuildReverseGlyphMap(char[] alphabet)
        {
            var map = new Dictionary<char, byte>(alphabet.Length);
            for (int i = 0; i < alphabet.Length; i++)
            {
                map[alphabet[i]] = (byte)i;
            }
            return map;
        }
    }
}