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

        public Decrypt(IOServer ioServer, Dictionary<Vector3Int, char> colorToCharKey, string charactersS)
        {
            this.ioServer = ioServer;
            this.ColorToCharKey = colorToCharKey;
            this.charactersS = charactersS;
        }

        /// <summary>
        /// Standalone passphrase constructor: derives iSeed, the inverse 3D ColorToCharKey lattice,
        /// and the shuffled glyph table directly without requiring an Encrypt instance.
        /// </summary>
        public Decrypt(IOServer ioServer, string passphrase)
        {
            this.ioServer = ioServer;
            InitializeWithPassphrase(passphrase);
        }

        /// <summary>
        /// Rebuilds iSeed, ColorToCharKey, and charactersS deterministically from a passphrase
        /// (or hardware entropy when passphrase is null or empty).
        /// </summary>
        public void InitializeWithPassphrase(string passphrase)
        {
            using (IEntropySource entropy = string.IsNullOrEmpty(passphrase)
                ? (IEntropySource)new HardwareEntropySource()
                : new PassphraseEntropySource(passphrase))
            {
                iSeed = new byte[4096];
                entropy.FillBytes(iSeed);

                HashSet<Vector3Int> occupied = new HashSet<Vector3Int>(characters.Length);
                ColorToCharKey = new Dictionary<Vector3Int, char>(characters.Length);
                CharToColorKey = new Dictionary<char, Vector3Int>(characters.Length);

                foreach (char ch in characters)
                {
                    if (CharToColorKey.ContainsKey(ch))
                        continue;

                    bool assigned = false;
                    while (!assigned)
                    {
                        int x = entropy.NextInt(256);
                        int y = entropy.NextInt(256);
                        int z = entropy.NextInt(256);
                        Vector3Int cPos = new Vector3Int(x, y, z);

                        if (occupied.Add(cPos))
                        {
                            ColorToCharKey.Add(cPos, ch);
                            CharToColorKey.Add(ch, cPos);
                            assigned = true;
                        }
                    }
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

            if (isString)
            {
                dataLengthTotal = eStringData.Length + (eStringData.Length / 3);
                sColArray = StringToVector(eStringData);
                ColorToString(sColArray);
            }
            else if (!isString)
            {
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

        public void ColorToString(Vector3Int[] cArray)
        {
            Vector3Int[] newCArray = Shift(cArray);
            isDecrypting = true;

            StringBuilder sb = new StringBuilder(newCArray.Length);

            for (int i = 0; i < newCArray.Length; i++)
            {
                char ch = CharLookup(newCArray[i]);
                sb.Append(ch);
                dataPos2 += 1;

                if (dataPos2 >= newCArray.Length)
                {
                    isDecrypting = false;
                    isDecrypted = true;
                }
            }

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
            Vector3Int[] tempV3 = new Vector3Int[s.Length / 3];

            Dictionary<char, int> charIndexMap = new Dictionary<char, int>(charactersS.Length);
            for (int cIdx = 0; cIdx < charactersS.Length; cIdx++)
            {
                if (!charIndexMap.ContainsKey(charactersS[cIdx]))
                    charIndexMap.Add(charactersS[cIdx], cIdx);
            }

            int vPos = 0;
            for (int i = 0; i < s.Length; i += 3)
            {
                int i1 = charIndexMap[s[i]];
                int i2 = charIndexMap[s[i + 1]];
                int i3 = charIndexMap[s[i + 2]];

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