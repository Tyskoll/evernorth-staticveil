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
        public Dictionary<int, char> IntToCharKey;
        public List<char> UsedChars;

        public int dataLengthTotal;
        public int dataPos1 = 0;
        public int dataPos2 = 0;
        public bool isEncrypted;
        public bool isEncrypting;
        public bool isString;

        /// <summary>
        /// Initializes Encrypt using either a passphrase (deterministic cross-machine mode)
        /// or hardware CSPRNG (ephemeral session mode when passphrase is null or empty).
        /// </summary>
        public Encrypt(string passphrase = null)
        {
            InitializeWithPassphrase(passphrase);
        }

        /// <summary>
        /// Rebuilds iSeed, the 3D coordinate lattice, and the shuffled glyph alphabet
        /// from the provided passphrase (or hardware entropy if empty).
        /// </summary>
        public void InitializeWithPassphrase(string passphrase)
        {
            using (IEntropySource entropy = string.IsNullOrEmpty(passphrase)
                ? (IEntropySource)new HardwareEntropySource()
                : new PassphraseEntropySource(passphrase))
            {
                iSeed = Seed(entropy);

                _occupiedCoords = new HashSet<Vector3Int>(characters.Length);
                CharToColorKey = new Dictionary<char, Vector3Int>(characters.Length);
                AssignCharColors(entropy);

                charactersS = Shuffle(charactersE, entropy);
                IntToCharKey = new Dictionary<int, char>();
            }
        }

        public void EncryptStart()
        {
            isEncrypting = true;
            isEncrypted = false;
            dataPos1 = 0;
            dataPos2 = 0;

            if (isString)
            {
                dataLengthTotal = stringData.Length * 2;
                eV3Data = StringToColor(stringData);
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

                bool assigned = false;
                while (!assigned)
                {
                    int x = entropy.NextInt(256);
                    int y = entropy.NextInt(256);
                    int z = entropy.NextInt(256);

                    Vector3Int cPos = new Vector3Int(x, y, z);

                    try
                    {
                        if (_occupiedCoords.Add(cPos))
                        {
                            SetCharColorPair(cPos, c);
                            assigned = true;
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"Error assigning char color: {e}");
                        break;
                    }
                }
            }
        }

        public void SetCharColorPair(Vector3Int col, char c)
        {
            CharToColorKey.Add(c, col);
        }

        public Vector3Int[] StringToColor(string s)
        {
            Vector3Int[] cArray = new Vector3Int[s.Length];

            for (int i = 0; i < cArray.Length; i++)
            {
                cArray[i] = ColorLookup(s[i]);
                dataPos1++;
            }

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

        Vector3Int ColorLookup(char c)
        {
            CharToColorKey.TryGetValue(c, out Vector3Int colV);
            return colV;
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