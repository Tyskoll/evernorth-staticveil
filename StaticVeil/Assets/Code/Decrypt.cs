using System;
using System.Collections.Generic;
using System.Text;

namespace Evernorth.StaticVeil.Core
{
    public sealed class DecryptResult
    {
        public bool Success;
        public string Plaintext;
        public byte[] PlaintextBytes;
        public byte[] ExtractedIv;
        public byte[] ExtractedCipherBytes;
        public string Diagnostic;
    }

    public static class Decrypt
    {
        public static DecryptResult DecryptFromCipherBytes(byte[] cipherBytes, byte[] iv, byte[] iSeed, string passphrase)
        {
            if (cipherBytes == null || cipherBytes.Length == 0)
            {
                return new DecryptResult
                {
                    Success = false,
                    Plaintext = string.Empty,
                    PlaintextBytes = Array.Empty<byte>(),
                    Diagnostic = "NO CIPHERTEXT"
                };
            }

            if (iv == null || iv.Length < Encrypt.IvLength)
            {
                return new DecryptResult
                {
                    Success = false,
                    Plaintext = string.Empty,
                    PlaintextBytes = Array.Empty<byte>(),
                    Diagnostic = "INVALID IV"
                };
            }

            byte[] activeISeed;
            if (!string.IsNullOrEmpty(passphrase))
            {
                activeISeed = Encrypt.DeriveISeed(passphrase, iv);
            }
            else
            {
                if (iSeed == null || iSeed.Length < Encrypt.ISeedLength)
                {
                    return new DecryptResult
                    {
                        Success = false,
                        Plaintext = string.Empty,
                        PlaintextBytes = Array.Empty<byte>(),
                        Diagnostic = "MISSING iSEED"
                    };
                }
                activeISeed = iSeed;
            }

            byte[] plainBytes = new byte[cipherBytes.Length];
            byte[] prev = new byte[Encrypt.IvLength];
            Buffer.BlockCopy(iv, 0, prev, 0, Encrypt.IvLength);

            for (int i = 0; i < cipherBytes.Length; i++)
            {
                int seedIdx = i % Encrypt.ISeedLength;
                int coordX = activeISeed[seedIdx];
                int coordY = activeISeed[(seedIdx + 1) % Encrypt.ISeedLength];
                int coordZ = activeISeed[(seedIdx + 2) % Encrypt.ISeedLength];
                byte latticeMix = (byte)(((coordX * 31) ^ (coordY * 17) ^ (coordZ * 13) ^ coordX) & 0xFF);

                byte currentCipher = cipherBytes[i];
                plainBytes[i] = (byte)(currentCipher ^ prev[i % Encrypt.IvLength] ^ latticeMix);
                prev[i % Encrypt.IvLength] = currentCipher;
            }

            string plaintext = Encoding.UTF8.GetString(plainBytes);

            return new DecryptResult
            {
                Success = true,
                Plaintext = plaintext,
                PlaintextBytes = plainBytes,
                ExtractedIv = iv,
                ExtractedCipherBytes = cipherBytes,
                Diagnostic = "DECRYPTED"
            };
        }

        public static DecryptResult DecryptFromGlyphText(string glyphText, byte[] fallbackIv, byte[] iSeed, string passphrase)
        {
            if (string.IsNullOrEmpty(glyphText))
            {
                return new DecryptResult
                {
                    Success = false,
                    Plaintext = string.Empty,
                    PlaintextBytes = Array.Empty<byte>(),
                    Diagnostic = "NO GLYPH TEXT"
                };
            }

            var bytes = new List<byte>(glyphText.Length);
            for (int i = 0; i < glyphText.Length; i++)
            {
                char c = glyphText[i];
                if (char.IsWhiteSpace(c)) continue;

                int decoded = Encrypt.TryGlyphToByte(c);
                if (decoded < 0)
                {
                    return new DecryptResult
                    {
                        Success = false,
                        Plaintext = string.Empty,
                        PlaintextBytes = Array.Empty<byte>(),
                        Diagnostic = $"INVALID GLYPH AT {i}"
                    };
                }
                bytes.Add((byte)decoded);
            }

            byte[] allBytes = bytes.ToArray();
            if (Encrypt.TryUnpackWireFrame(allBytes, out byte[] framedIv, out byte[] framedCipher, out _))
            {
                return DecryptFromCipherBytes(framedCipher, framedIv, iSeed, passphrase);
            }

            return DecryptFromCipherBytes(allBytes, fallbackIv, iSeed, passphrase);
        }
    }
}