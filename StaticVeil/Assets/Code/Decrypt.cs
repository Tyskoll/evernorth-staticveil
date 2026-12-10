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
        public byte[] ExtractedMacTag;
        public byte[] ExtractedCipherBytes;
        public string Diagnostic;
    }

    public static class Decrypt
    {
        public static DecryptResult DecryptAuthenticated(byte[] cipherBytes, byte[] iv, byte[] macTag, string passphrase)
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

            if (macTag == null || macTag.Length < Encrypt.MacLength)
            {
                return new DecryptResult
                {
                    Success = false,
                    Plaintext = string.Empty,
                    PlaintextBytes = Array.Empty<byte>(),
                    Diagnostic = "MISSING AUTH TAG"
                };
            }

            if (string.IsNullOrEmpty(passphrase))
            {
                return new DecryptResult
                {
                    Success = false,
                    Plaintext = string.Empty,
                    PlaintextBytes = Array.Empty<byte>(),
                    Diagnostic = "PASSPHRASE REQUIRED"
                };
            }

            Encrypt.DeriveKeysAndPreview(passphrase, iv, out byte[] encKey, out byte[] macKey, out _);

            // Verify HMAC-SHA256 tag BEFORE decrypting (Encrypt-then-MAC)
            byte[] expectedMac = Encrypt.ComputeAuthTag(macKey, iv, cipherBytes);
            if (!Encrypt.ConstantTimeEquals(macTag, expectedMac))
            {
                return new DecryptResult
                {
                    Success = false,
                    Plaintext = string.Empty,
                    PlaintextBytes = Array.Empty<byte>(),
                    ExtractedIv = iv,
                    ExtractedMacTag = macTag,
                    ExtractedCipherBytes = cipherBytes,
                    Diagnostic = "AUTH TAG MISMATCH (TAMPERED OR WRONG KEY)"
                };
            }

            byte[] plainBytes = Encrypt.Aes256CtrTransform(encKey, iv, cipherBytes);
            string plaintext = Encoding.UTF8.GetString(plainBytes);

            return new DecryptResult
            {
                Success = true,
                Plaintext = plaintext,
                PlaintextBytes = plainBytes,
                ExtractedIv = iv,
                ExtractedMacTag = macTag,
                ExtractedCipherBytes = cipherBytes,
                Diagnostic = "VERIFIED & DECRYPTED"
            };
        }

        public static DecryptResult DecryptFromGlyphText(string glyphText, string passphrase)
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
            if (!Encrypt.TryUnpackWireFrame(allBytes, out byte[] iv, out byte[] macTag, out byte[] cipherBytes, out string err))
            {
                return new DecryptResult
                {
                    Success = false,
                    Plaintext = string.Empty,
                    PlaintextBytes = Array.Empty<byte>(),
                    Diagnostic = err
                };
            }

            return DecryptAuthenticated(cipherBytes, iv, macTag, passphrase);
        }
    }
}