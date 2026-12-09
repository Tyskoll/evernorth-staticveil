using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Evernorth.ColourCodes
{
    public class Decrypt
    {
        public IOServer ioServer;

        public Dictionary<Vector3Int, char> ColorToCharKey;
        public Dictionary<char, Vector3Int> CharToColorKey;
        public Vector3Int Utf8EscapeVec;
        public Dictionary<Vector3Int, byte> ColorToByteKey;
        public string characters = "AaBbCcDdEeFfGgHhIiJjKkLlMmNnOoPpQqRrSsTtUuVvWwXxYyZz1234567890!@#$£%^&*()-_=+[{]}|\\;:'\",./<>?`~ \n\r\t";
        public string charactersE = "AaBbCcDdEeFfGgHhIiJjKkLlMmNnOoPpQqRrSsTtUuVvWwXxYyZz1234567890™!%^&*<>?¤†×÷‡±¶§«»©®æÆÇ;()ÊËÉÈìÍÌÎÏ.œŒôöòõøÓÔÕØÒšŠûÙÚÛŸýÝžŽªÞþƒßµðÐ¬¿¡¥£€¢¹²³½¼¾¦üéâäàåçêëèïîùÿÖÜáíóúñÑАБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюяᚠᚢᚦᚨᚱᚲᚷᚹᚺᚾᛁᛃᛇᛈᛉᛊᛏᛒᛖᛗᛚᛜᛞᛟ";
        public string charactersS;

        public byte[] iSeed;

        public Vector3Int[] colArray;
        public string eStringData;
        public Vector3Int[] sColArray;
        public string outputText;

        Vector3Int colV = new Vector3Int(0, 0, 0);
        char c = '\u0000';

        public int dataLengthTotal;
        public int dataPos1 = 0;
        public int dataPos2 = 0;
        public bool isDecrypting;
        public bool isDecrypted;
        public bool isString;

        public string outString;
        public Vector3Int[] cArray;

        private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        public Decrypt(IOServer ioServer, Dictionary<Vector3Int, char> colorToCharKey, string charactersS)
        {
            this.ioServer = ioServer;
            this.ColorToCharKey = colorToCharKey;
            this.charactersS = charactersS;
        }

        /// <summary>
        /// Standalone passphrase constructor: derives iSeed, the inverse 3D ColorToCharKey lattice,
        /// the UTF-8 escape voxels, and the shuffled glyph table directly without requiring an Encrypt instance.
        /// </summary>
        public Decrypt(IOServer ioServer, string passphrase)
        {
            this.ioServer = ioServer;
            InitializeWithPassphrase(passphrase);
        }

        /// <summary>
        /// Rebuilds iSeed, ColorToCharKey, Utf8EscapeVec, ColorToByteKey, and charactersS
        /// deterministically from a passphrase (or hardware entropy when passphrase is null or empty).
        /// </summary>
        public void InitializeWithPassphrase(string passphrase)
        {
            using (IEntropySource entropy = string.IsNullOrEmpty(passphrase)
                ? (IEntropySource)new HardwareEntropySource()
                : new PassphraseEntropySource(passphrase))
            {
                iSeed = new byte[4096];
                entropy.FillBytes(iSeed);

                HashSet<Vector3Int> occupied = new HashSet<Vector3Int>(characters.Length + 257);
                ColorToCharKey = new Dictionary<Vector3Int, char>(characters.Length);
                CharToColorKey = new Dictionary<char, Vector3Int>(characters.Length);

                Vector3Int AllocUniqueVoxel()
                {
                    while (true)
                    {
                        int x = entropy.NextInt(256);
                        int y = entropy.NextInt(256);
                        int z = entropy.NextInt(256);
                        Vector3Int cPos = new Vector3Int(x, y, z);

                        if (occupied.Add(cPos))
                            return cPos;
                    }
                }

                foreach (char ch in characters)
                {
                    if (CharToColorKey.ContainsKey(ch))
                        continue;

                    Vector3Int cPos = AllocUniqueVoxel();
                    ColorToCharKey.Add(cPos, ch);
                    CharToColorKey.Add(ch, cPos);
                }

                char[] array = charactersE.ToCharArray();
                int n = array.Length;
                while (n > 1)
                {
                    n--;
                    int k = entropy.NextInt(n + 1);
                    char value = array[k];
                    array[k] = array[n];
                    array[n] = value;
                }
                charactersS = new string(array);

                // Rebuild exact matching UTF-8 escape sentinel + 256 byte voxels
                Utf8EscapeVec = AllocUniqueVoxel();
                ColorToByteKey = new Dictionary<Vector3Int, byte>(256);
                for (int b = 0; b < 256; b++)
                {
                    Vector3Int bytePos = AllocUniqueVoxel();
                    ColorToByteKey.Add(bytePos, (byte)b);
                }
            }
        }

        public void ReceiveData(Vector3Int[] dStream)
        {
            colArray = dStream;
        }

        public void ReceiveSData(string sDStream)
        {
            eStringData = sDStream;
        }

        public void DecryptStart()
        {
            isDecrypting = true;
            isDecrypted = false;
            dataPos1 = 0;
            dataPos2 = 0;
            outputText = string.Empty;

            if (isString)
            {
                if (string.IsNullOrEmpty(eStringData))
                {
                    dataLengthTotal = 0;
                    isDecrypting = false;
                    isDecrypted = true;
                    return;
                }

                sColArray = StringToVector(eStringData);
                dataLengthTotal = sColArray.Length * 2;
                ColorToString(sColArray);
            }
            else
            {
                if (colArray == null || colArray.Length == 0)
                {
                    dataLengthTotal = 0;
                    isDecrypting = false;
                    isDecrypted = true;
                    return;
                }

                dataLengthTotal = colArray.Length;
                ColorToString(colArray);
            }
        }

        public Vector3Int[] StringToColor(string eSData)
        {
            isDecrypting = true;
            Vector3Int[] cArray = new Vector3Int[eSData.Length];

            for (int i = 0; i < eSData.Length; i++)
            {
                Vector3Int v = ColorLookup(eSData[i]);
                cArray[i] += v;
                dataPos1 += 1;
            }

            return cArray;
        }

        Vector3Int ColorLookup(char c)
        {
            try
            {
                CharToColorKey.TryGetValue(c, out colV);
                return colV;
            }
            catch (Exception)
            {
                Debug.Log($"colour not found for {c}");
            }

            return colV;
        }

        private bool TryDecodeUtf8Escape(Vector3Int[] voxels, int startIndex, out string decodedText, out int nextIndex)
        {
            decodedText = null;
            nextIndex = startIndex;

            if (ColorToByteKey == null || startIndex + 2 >= voxels.Length)
                return false;

            if (!ColorToByteKey.TryGetValue(voxels[startIndex + 1], out byte byteCount) || byteCount < 1 || byteCount > 4)
                return false;

            if (startIndex + 1 + byteCount >= voxels.Length)
                return false;

            byte[] bytes = new byte[byteCount];
            for (int b = 0; b < byteCount; b++)
            {
                if (!ColorToByteKey.TryGetValue(voxels[startIndex + 2 + b], out byte byteVal))
                    return false;

                bytes[b] = byteVal;
            }

            // Reconstruct WTF-8 encoded lone UTF-16 surrogates (0xED 0xA0..0xBF 0x80..0xBF)
            if (byteCount == 3 && bytes[0] == 0xED && (bytes[1] & 0xE0) == 0xA0 && (bytes[2] & 0xC0) == 0x80)
            {
                char surrogate = (char)(((bytes[0] & 0x0F) << 12) | ((bytes[1] & 0x3F) << 6) | (bytes[2] & 0x3F));
                decodedText = surrogate.ToString();
                nextIndex = startIndex + 1 + byteCount;
                return true;
            }

            try
            {
                decodedText = StrictUtf8.GetString(bytes);
                nextIndex = startIndex + 1 + byteCount;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void ColorToString(Vector3Int[] cArray)
        {
            Vector3Int[] newCArray = Shift(cArray);
            isDecrypting = true;

            StringBuilder sb = new StringBuilder(newCArray.Length);

            for (int i = 0; i < newCArray.Length; i++)
            {
                if (newCArray[i] == Utf8EscapeVec && TryDecodeUtf8Escape(newCArray, i, out string escapedText, out int nextIdx))
                {
                    sb.Append(escapedText);
                    dataPos2 += (nextIdx - i) + 1;
                    i = nextIdx;
                }
                else
                {
                    char ch = CharLookup(newCArray[i]);
                    sb.Append(ch);
                    dataPos2 += 1;
                }
            }

            isDecrypting = false;
            isDecrypted = true;
            outputText = sb.ToString();
        }

        char CharLookup(Vector3Int col)
        {
            colV.x = col.x;
            colV.y = col.y;
            colV.z = col.z;

            if (ColorToCharKey != null && ColorToCharKey.TryGetValue(colV, out c))
                return c;

            // Fallback when a wrong passphrase produces unmapped 3D coordinates:
            // avoid '\u0000' (which truncates TextMeshPro strings) and emit a visible scrambled glyph instead.
            if (!string.IsNullOrEmpty(charactersS))
                return charactersS[(col.x ^ col.y ^ col.z) % charactersS.Length];

            return '?';
        }

        public Vector3Int[] Shift(Vector3Int[] cArray)
        {
            if (cArray == null || cArray.Length == 0)
                return cArray;

            int seedPos = 0;
            Vector3Int prev = new Vector3Int(iSeed[0], iSeed[1], iSeed[2]);

            for (int i = 0; i < cArray.Length; i++)
            {
                if (seedPos + 3 >= iSeed.Length)
                    seedPos = 0;

                Vector3Int currentCipher = cArray[i];

                // 1. Reverse Cipher Block Chaining (XOR diffusion)
                int x = cArray[i].x ^ prev.x;
                int y = cArray[i].y ^ prev.y;
                int z = cArray[i].z ^ prev.z;

                // 2. Reverse full 0-255 modulo keystream shift (+256 prevents negative modulo in C#)
                x = (x - iSeed[seedPos] + 256) % 256;
                y = (y + iSeed[seedPos + 1]) % 256;
                z = (z - iSeed[seedPos + 2] + 256) % 256;

                cArray[i] = new Vector3Int(x, y, z);
                prev = currentCipher;

                seedPos += 4;
            }

            return cArray;
        }

        public Vector3Int[] StringToVector(string s)
        {
            isDecrypting = true;
            string trimmed = s != null ? s.Trim() : string.Empty;
            if (trimmed.Length == 0 || trimmed.Length % 3 != 0)
                throw new FormatException("256-Glyph ciphertext length must be a non-zero multiple of 3.");

            Vector3Int[] tempV3 = new Vector3Int[trimmed.Length / 3];

            Dictionary<char, int> charIndexMap = new Dictionary<char, int>(charactersS.Length);
            for (int cIdx = 0; cIdx < charactersS.Length; cIdx++)
            {
                if (!charIndexMap.ContainsKey(charactersS[cIdx]))
                    charIndexMap.Add(charactersS[cIdx], cIdx);
            }

            int vPos = 0;
            for (int i = 0; i < trimmed.Length; i += 3)
            {
                if (!charIndexMap.TryGetValue(trimmed[i], out int i1) ||
                    !charIndexMap.TryGetValue(trimmed[i + 1], out int i2) ||
                    !charIndexMap.TryGetValue(trimmed[i + 2], out int i3))
                {
                    throw new FormatException($"Unrecognized glyph encountered at position {i}.");
                }

                tempV3[vPos] = new Vector3Int(i1, i2, i3);
                vPos++;
                dataPos1 += 1;
            }

            return tempV3;
        }

        /// <summary>
        /// Reads encrypted RGB pixels back from a Texture2D in the exact iteration order
        /// written by Texture.CreateTexture(), stopping cleanly at the first Alpha == 0 padding pixel.
        /// Must be called on Unity's Main Thread before passing the resulting array to DecryptStart().
        /// </summary>
        public Vector3Int[] GetPixel(Texture2D sourceTexture)
        {
            if (sourceTexture == null)
                throw new ArgumentNullException(nameof(sourceTexture));

            int width = sourceTexture.width;
            int height = sourceTexture.height;

            // Single native C++ -> C# readback instead of thousands of individual GetPixel(x, y) calls
            Color32[] pixels = sourceTexture.GetPixels32();
            List<Vector3Int> extracted = new List<Vector3Int>(pixels.Length);

            for (int bY = height - 1; bY >= 0; bY--)
            {
                int rowOffset = bY * width;
                for (int bX = width - 1; bX >= 0; bX--)
                {
                    Color32 px = pixels[rowOffset + bX];

                    // Alpha == 0 marks trailing padding written by Texture.CreateTexture()
                    if (px.a == 0)
                        return extracted.ToArray();

                    extracted.Add(new Vector3Int(px.r, px.g, px.b));
                }
            }

            return extracted.ToArray();
        }
    }
}