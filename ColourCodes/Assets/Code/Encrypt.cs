using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Evernorth.ColourCodes
{
    public class Encrypt
    {
        private HashSet<Vector3Int> _occupiedCoords;
        public string characters = "AaBbCcDdEeFfGgHhIiJjKkLlMmNnOoPpQqRrSsTtUuVvWwXxYyZz1234567890!@#$£%^&*()-_=+[{]}|\\;:'\",./<>?`~ \n\r\t";
        public string charactersE = "AaBbCcDdEeFfGgHhIiJjKkLlMmNnOoPpQqRrSsTtUuVvWwXxYyZz1234567890™!%^&*<>?¤†×÷‡±¶§«»©®æÆÇ;()ÊËÉÈìÍÌÎÏ.œŒôöòõøÓÔÕØÒšŠûÙÚÛŸýÝžŽªÞþƒßµðÐ¬¿¡¥£€¢¹²³½¼¾¦üéâäàåçêëèïîùÿÖÜáíóúñÑАБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюяᚠᚢᚦᚨᚱᚲᚷᚹᚺᚾᛁᛃᛇᛈᛉᛊᛏᛒᛖᛗᛚᛜᛞᛟ";
        public string charactersS;

        public byte[] iSeed;
        public string iSeedTxt;
        public int uniqueValueCount;

        public string stringData;
        public string vString;
        public Vector3Int[] eV3Data;
        public string eStringData;

        public Dictionary<char, Vector3Int> CharToColorKey;
        public Dictionary<Vector3Int, char> ColorToCharKey;
        public Vector3Int Utf8EscapeVec;
        public Vector3Int[] ByteToColorKey;
        public Dictionary<int, char> IntToCharKey;
        public List<char> UsedChars;

        public int dataLengthTotal;
        public int dataPos1 = 0;
        public int dataPos2 = 0;
        public bool isEncrypted;
        public bool isEncrypting;
        public bool isString;

        private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        /// <summary>
        /// Initializes Encrypt using either a passphrase (deterministic cross-machine mode)
        /// or hardware CSPRNG (ephemeral session mode when passphrase is null or empty).
        /// </summary>
        public Encrypt(string passphrase = null)
        {
            InitializeWithPassphrase(passphrase);
        }

        /// <summary>
        /// Rebuilds iSeed, the 3D coordinate lattice, the shuffled glyph alphabet,
        /// and the full-Unicode UTF-8 escape voxels from the provided passphrase.
        /// </summary>
        public void InitializeWithPassphrase(string passphrase)
        {
            using (IEntropySource entropy = string.IsNullOrEmpty(passphrase)
                ? (IEntropySource)new HardwareEntropySource()
                : new PassphraseEntropySource(passphrase))
            {
                iSeed = Seed(entropy);

                _occupiedCoords = new HashSet<Vector3Int>(characters.Length + 257);
                CharToColorKey = new Dictionary<char, Vector3Int>(characters.Length);
                ColorToCharKey = new Dictionary<Vector3Int, char>(characters.Length);
                AssignCharColors(entropy);

                charactersS = Shuffle(charactersE, entropy);

                // Reserve collision-free UTF-8 escape sentinel + 256 byte voxels for arbitrary Unicode symbols
                Utf8EscapeVec = AllocUniqueVoxel(entropy);
                ByteToColorKey = new Vector3Int[256];
                for (int b = 0; b < 256; b++)
                {
                    ByteToColorKey[b] = AllocUniqueVoxel(entropy);
                }

                IntToCharKey = new Dictionary<int, char>();
            }
        }

        private Vector3Int AllocUniqueVoxel(IEntropySource entropy)
        {
            while (true)
            {
                int x = entropy.NextInt(256);
                int y = entropy.NextInt(256);
                int z = entropy.NextInt(256);
                Vector3Int cPos = new Vector3Int(x, y, z);

                if (_occupiedCoords.Add(cPos))
                    return cPos;
            }
        }

        public void EncryptStart()
        {
            isEncrypting = true;
            isEncrypted = false;
            dataPos1 = 0;
            dataPos2 = 0;
            eStringData = string.Empty;
            vString = string.Empty;

            if (string.IsNullOrEmpty(stringData))
            {
                dataLengthTotal = 0;
                eV3Data = Array.Empty<Vector3Int>();
                isEncrypting = false;
                isEncrypted = true;
                return;
            }

            if (isString)
            {
                eV3Data = StringToColor(stringData);
                dataLengthTotal = stringData.Length + eV3Data.Length;
                eStringData = VectorToString(eV3Data);
            }
            else
            {
                dataLengthTotal = stringData.Length;
                eV3Data = StringToColor(stringData);
            }

            isEncrypting = false;
        }

        public void AssignCharColors(IEntropySource entropy)
        {
            foreach (char c in characters)
            {
                if (CharToColorKey.ContainsKey(c))
                    continue;

                Vector3Int cPos = AllocUniqueVoxel(entropy);
                SetCharColorPair(cPos, c);
            }
        }

        public void SetCharColorPair(Vector3Int col, char c)
        {
            CharToColorKey.Add(c, col);
            ColorToCharKey.Add(col, c);
        }

        /// <summary>
        /// Encodes any string (including supplementary surrogate pairs, smart punctuation,
        /// and lone UTF-16 surrogates) into collision-free 3D voxels before applying shift + CBC-XOR.
        /// </summary>
        public Vector3Int[] StringToColor(string s)
        {
            List<Vector3Int> rawVoxels = new List<Vector3Int>(s.Length);

            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];

                // Handle valid UTF-16 surrogate pairs (emojis / astral plane U+10000..U+10FFFF) as a single scalar value
                if (char.IsHighSurrogate(ch) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    string scalarStr = s.Substring(i, 2);
                    byte[] utf8Bytes = StrictUtf8.GetBytes(scalarStr);
                    rawVoxels.Add(Utf8EscapeVec);
                    rawVoxels.Add(ByteToColorKey[utf8Bytes.Length]);
                    for (int b = 0; b < utf8Bytes.Length; b++)
                    {
                        rawVoxels.Add(ByteToColorKey[utf8Bytes[b]]);
                    }
                    i++;
                    dataPos1 += 2;
                    continue;
                }

                if (CharToColorKey.TryGetValue(ch, out Vector3Int colV))
                {
                    rawVoxels.Add(colV);
                }
                else if (char.IsSurrogate(ch))
                {
                    // Preserve lone UTF-16 surrogates via WTF-8 3-byte sequence without U+FFFD replacement
                    int code = ch;
                    rawVoxels.Add(Utf8EscapeVec);
                    rawVoxels.Add(ByteToColorKey[3]);
                    rawVoxels.Add(ByteToColorKey[0xE0 | (code >> 12)]);
                    rawVoxels.Add(ByteToColorKey[0x80 | ((code >> 6) & 0x3F)]);
                    rawVoxels.Add(ByteToColorKey[0x80 | (code & 0x3F)]);
                }
                else
                {
                    byte[] utf8Bytes = StrictUtf8.GetBytes(new[] { ch });
                    rawVoxels.Add(Utf8EscapeVec);
                    rawVoxels.Add(ByteToColorKey[utf8Bytes.Length]);
                    for (int b = 0; b < utf8Bytes.Length; b++)
                    {
                        rawVoxels.Add(ByteToColorKey[utf8Bytes[b]]);
                    }
                }

                dataPos1++;
            }

            Vector3Int[] cArray = rawVoxels.ToArray();
            Shift(cArray);

            if (!isString)
                isEncrypted = true;

            return cArray;
        }

        public string Shuffle(string str, IEntropySource entropy)
        {
            char[] array = str.ToCharArray();
            int n = array.Length;
            while (n > 1)
            {
                n--;
                int k = entropy.NextInt(n + 1);
                char value = array[k];
                array[k] = array[n];
                array[n] = value;
            }
            return new string(array);
        }

        public byte[] Seed(IEntropySource entropy)
        {
            byte[] seedValue = new byte[4096];
            entropy.FillBytes(seedValue);

            StringBuilder sb = new StringBuilder(seedValue.Length * 2);
            for (int i = 0; i < seedValue.Length; i++)
            {
                sb.Append(seedValue[i].ToString("X2"));
            }

            iSeed = seedValue;
            iSeedTxt = sb.ToString();

            return seedValue;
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

                // 1. Polyalphabetic keystream shift across full 0-255 byte range
                int x = (cArray[i].x + iSeed[seedPos]) % 256;
                int y = (cArray[i].y - iSeed[seedPos + 1] + 256) % 256;
                int z = (cArray[i].z + iSeed[seedPos + 2]) % 256;

                // 2. Cipher Block Chaining (XOR diffusion with previous encrypted pixel)
                x ^= prev.x;
                y ^= prev.y;
                z ^= prev.z;

                cArray[i] = new Vector3Int(x, y, z);
                prev = cArray[i];

                seedPos += 4;
            }

            uniqueValueCount = cArray.Distinct().Count();
            return cArray;
        }

        public string VectorToString(Vector3Int[] eV3Data)
        {
            StringBuilder sb = new StringBuilder(eV3Data.Length * 3);

            for (int i = 0; i < eV3Data.Length; i++)
            {
                try
                {
                    sb.Append(charactersS[eV3Data[i].x]);
                    sb.Append(charactersS[eV3Data[i].y]);
                    sb.Append(charactersS[eV3Data[i].z]);
                }
                catch (Exception e)
                {
                    Debug.LogError($"ERROR at DataPos {dataPos2}: {e}");
                }

                dataPos2 += 1;
            }

            vString = sb.ToString();

            if (isString)
                isEncrypted = true;

            return vString;
        }
    }
}