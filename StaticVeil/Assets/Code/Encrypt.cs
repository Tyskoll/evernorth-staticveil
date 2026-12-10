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
        public byte[] MacTag;
        public byte[] ISeed;
        public byte[] FramedCarrierBytes;
        public string GlyphCiphertext;
        public bool UsedPassphrase;
    }

    public static class Encrypt
    {
        public const int ISeedLength = 4096;
        public const int IvLength = 16;
        public const int MacLength = 32;
        public const int Pbkdf2Iterations = 310000;
        // 16B IV + 4B big-endian uint32 cipher length + 32B HMAC-SHA256 tag
        public const int WireHeaderLength = 52;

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

            byte[] encKey = new byte[32];
            byte[] macKey = new byte[32];
            byte[] iSeed = new byte[ISeedLength];

            if (hasPassphrase)
            {
                DeriveKeysAndPreview(passphrase, iv, out encKey, out macKey, out iSeed);
            }
            else
            {
                using (var rng = RandomNumberGenerator.Create())
                {
                    rng.GetBytes(encKey);
                    rng.GetBytes(macKey);
                }
                iSeed = GenerateAesCtrStream(encKey, iv, ISeedLength);
            }

            // Standard AES-256-CTR encryption
            byte[] cipherBytes = Aes256CtrTransform(encKey, iv, payloadBytes);

            // Encrypt-then-MAC: HMAC-SHA256 over [IV (16B) || CipherLenBE (4B) || CipherBytes]
            byte[] macTag = ComputeAuthTag(macKey, iv, cipherBytes);

            byte[] framedBytes = PackWireFrame(iv, macTag, cipherBytes);

            var sb = new StringBuilder(framedBytes.Length);
            for (int i = 0; i < framedBytes.Length; i++)
            {
                sb.Append(GlyphAlphabet[framedBytes[i]]);
            }

            return new EncryptResult
            {
                CipherBytes = cipherBytes,
                IV = iv,
                MacTag = macTag,
                ISeed = iSeed,
                FramedCarrierBytes = framedBytes,
                GlyphCiphertext = sb.ToString(),
                UsedPassphrase = hasPassphrase
            };
        }

        public static void DeriveKeysAndPreview(string passphrase, byte[] iv, out byte[] encKey, out byte[] macKey, out byte[] iSeedPreview)
        {
            byte[] master64;
            using (var kdf = new Rfc2898DeriveBytes(passphrase, iv, Pbkdf2Iterations, HashAlgorithmName.SHA256))
            {
                master64 = kdf.GetBytes(64);
            }

            encKey = new byte[32];
            macKey = new byte[32];
            Buffer.BlockCopy(master64, 0, encKey, 0, 32);
            Buffer.BlockCopy(master64, 32, macKey, 0, 32);

            iSeedPreview = GenerateAesCtrStream(encKey, iv, ISeedLength);
        }

        public static byte[] GenerateAesCtrStream(byte[] encKey, byte[] iv, int byteCount)
        {
            byte[] zeros = new byte[byteCount];
            return Aes256CtrTransform(encKey, iv, zeros);
        }

        public static byte[] Aes256CtrTransform(byte[] key32, byte[] iv16, byte[] input)
        {
            if (input == null || input.Length == 0) return Array.Empty<byte>();

            byte[] output = new byte[input.Length];
            using (var aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.None;
                aes.Key = key32;

                using (var encryptor = aes.CreateEncryptor())
                {
                    byte[] counterBlock = new byte[16];
                    Buffer.BlockCopy(iv16, 0, counterBlock, 0, Math.Min(iv16.Length, 16));
                    byte[] keystreamBlock = new byte[16];

                    int offset = 0;
                    while (offset < input.Length)
                    {
                        encryptor.TransformBlock(counterBlock, 0, 16, keystreamBlock, 0);
                        int chunk = Math.Min(16, input.Length - offset);
                        for (int j = 0; j < chunk; j++)
                        {
                            output[offset + j] = (byte)(input[offset + j] ^ keystreamBlock[j]);
                        }
                        offset += chunk;

                        // Increment 128-bit big-endian counter
                        for (int c = 15; c >= 0; c--)
                        {
                            if (++counterBlock[c] != 0) break;
                        }
                    }
                }
            }
            return output;
        }

        public static byte[] ComputeAuthTag(byte[] macKey32, byte[] iv16, byte[] cipherBytes)
        {
            int cipherLen = cipherBytes?.Length ?? 0;
            byte[] authInput = new byte[IvLength + 4 + cipherLen];
            Buffer.BlockCopy(iv16, 0, authInput, 0, IvLength);

            uint len = (uint)cipherLen;
            authInput[16] = (byte)((len >> 24) & 0xFF);
            authInput[17] = (byte)((len >> 16) & 0xFF);
            authInput[18] = (byte)((len >> 8) & 0xFF);
            authInput[19] = (byte)(len & 0xFF);

            if (cipherLen > 0)
            {
                Buffer.BlockCopy(cipherBytes, 0, authInput, 20, cipherLen);
            }

            using (var hmac = new HMACSHA256(macKey32))
            {
                return hmac.ComputeHash(authInput);
            }
        }

        public static bool ConstantTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }

        /// <summary>
        /// Wire frame: [16B IV] + [4B Big-Endian uint32 CipherLen] + [32B HMAC-SHA256] + [CipherBytes]
        /// </summary>
        public static byte[] PackWireFrame(byte[] iv, byte[] macTag, byte[] cipherBytes)
        {
            if (iv == null || iv.Length < IvLength)
                throw new ArgumentException("IV must be 16 bytes.", nameof(iv));
            if (macTag == null || macTag.Length < MacLength)
                throw new ArgumentException("MAC tag must be 32 bytes.", nameof(macTag));

            int cipherLen = cipherBytes?.Length ?? 0;
            byte[] framed = new byte[WireHeaderLength + cipherLen];
            Buffer.BlockCopy(iv, 0, framed, 0, IvLength);

            uint len = (uint)cipherLen;
            framed[16] = (byte)((len >> 24) & 0xFF);
            framed[17] = (byte)((len >> 16) & 0xFF);
            framed[18] = (byte)((len >> 8) & 0xFF);
            framed[19] = (byte)(len & 0xFF);

            Buffer.BlockCopy(macTag, 0, framed, 20, MacLength);

            if (cipherLen > 0)
            {
                Buffer.BlockCopy(cipherBytes, 0, framed, WireHeaderLength, cipherLen);
            }
            return framed;
        }

        public static bool TryUnpackWireFrame(byte[] framedBytes, out byte[] iv, out byte[] macTag, out byte[] cipherBytes, out string error)
        {
            iv = null;
            macTag = null;
            cipherBytes = null;
            error = null;

            if (framedBytes == null || framedBytes.Length < WireHeaderLength)
            {
                error = "CARRIER TOO SHORT (<52B AEAD HEADER)";
                return false;
            }

            iv = new byte[IvLength];
            Buffer.BlockCopy(framedBytes, 0, iv, 0, IvLength);

            uint cipherLen = ((uint)framedBytes[16] << 24)
                           | ((uint)framedBytes[17] << 16)
                           | ((uint)framedBytes[18] << 8)
                           | framedBytes[19];

            int available = framedBytes.Length - WireHeaderLength;
            if (cipherLen > (uint)available)
            {
                error = "TRUNCATED CARRIER PAYLOAD";
                return false;
            }

            macTag = new byte[MacLength];
            Buffer.BlockCopy(framedBytes, 20, macTag, 0, MacLength);

            cipherBytes = new byte[cipherLen];
            if (cipherLen > 0)
            {
                Buffer.BlockCopy(framedBytes, WireHeaderLength, cipherBytes, 0, (int)cipherLen);
            }
            return true;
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