using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Evernorth.ColourCodes
{
    public class Encrypt
    {
        public char[,,] CharArray3D;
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

        public void UniqueStringCheck()
        {
            // For testing
            CheckUnique(charactersE);
        }

        public void CheckUnique(string str)
        {
            // For testing
            string repeated = "";
            string one = "";
            string two = "";
            for (int i = 0; i < str.Length; i++)
            {
                one = str.Substring(i, 1);
                for (int j = 0; j < str.Length; j++)
                {
                    two = str.Substring(j, 1);
                    if ((one == two) && (i != j))
                    {
                        repeated = repeated + $"{one}\n";
                    }
                }
            }
        }

        public Encrypt()
        {
            // For testing
            // UniqueStringCheck();

            iSeed = Seed();

            CharArray3D = new char[256, 256, 256];
            CharToColorKey = new Dictionary<char, Vector3Int>();
            AssignCharColors();

            charactersS = Shuffle(charactersE);

            IntToCharKey = new Dictionary<int, char>();
        }

        public void EncryptStart()
        {
            isEncrypting = true;

            if (isString)
            {
                dataLengthTotal = stringData.Length * 2; // + (stringData.Length * 3);

                eV3Data = new Vector3Int[stringData.Length];
                eV3Data = StringToColor(stringData);

                Debug.Log($"StringDataL: {stringData.Length}");
                Debug.Log($"eV3DataL: {eV3Data.Length}");

                eStringData = VectorToString(eV3Data);
            }
            else if (!isString)
            {
                dataLengthTotal = CharArray3D.Length;
                eV3Data = StringToColor(stringData);
            }

            isEncrypting = false;
        }

        // Generate cryptographically random, collision-free Vector3Int for each char in character string
        public void AssignCharColors()
        {
            foreach (char c in characters)
            {
                if (CharToColorKey.ContainsKey(c))
                    continue;

                bool assigned = false;
                while (!assigned)
                {
                    int x = RandomNumberGenerator.GetInt32(0, 256);
                    int y = RandomNumberGenerator.GetInt32(0, 256);
                    int z = RandomNumberGenerator.GetInt32(0, 256);

                    Vector3Int cPos = new Vector3Int(x, y, z);

                    try
                    {
                        if (IndexZero(cPos))
                        {
                            CharArray3D[cPos.x, cPos.y, cPos.z] = c;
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

        // Check if the index position is empty
        public bool IndexZero(Vector3Int cPos)
        {
            return CharArray3D[cPos.x, cPos.y, cPos.z] == '\u0000';
        }

        // Add a KeyValuePair to the dictionary
        public void SetCharColorPair(Vector3Int col, char c)
        {
            CharToColorKey.Add(c, col);
        }

        // Encode our provided string as Vector3Int using ColorLookup()
        public Vector3Int[] StringToColor(string s)
        {
            Vector3Int[] cArray = new Vector3Int[s.Length];

            for (int i = 0; i < cArray.Length; i++)
            {
                Vector3Int colV = ColorLookup(s[i]);
                cArray[i] = colV;
                dataPos1++;
            }

            Shift(cArray);

            if (!isString)
                isEncrypted = true;

            return cArray;
        }

        public string Shuffle(string str)
        {
            char[] array = str.ToCharArray();
            int n = array.Length;
            while (n > 1)
            {
                n--;
                int k = RandomNumberGenerator.GetInt32(0, n + 1);
                char value = array[k];
                array[k] = array[n];
                array[n] = value;
            }
            return new string(array);
        }

        // Look up a character and get a Vector3Int from the dictionary
        Vector3Int ColorLookup(char c)
        {
            Vector3Int colV;
            CharToColorKey.TryGetValue(c, out colV);

            return colV;
        }

        char CharLookup(Vector3Int ev3)
        {
            char c;
            ColorToCharKey.TryGetValue(ev3, out c);

            return c;
        }

        public byte[] Seed()
        {
            byte[] seedValue = new byte[4096];
            RandomNumberGenerator.Fill(seedValue);

            // iSeed printing (hexadecimal representation for full 0-255 byte range)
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

            // Initialization Vector (IV) derived from the start of the cryptographic seed
            Vector3Int prev = new Vector3Int(iSeed[0], iSeed[1], iSeed[2]);

            for (int i = 0; i < cArray.Length; i++)
            {
                if (seedPos + 3 >= iSeed.Length)
                    seedPos = 0;

                // 1. Polyalphabetic keystream shift across the full 0-255 byte range
                int x = (cArray[i].x + iSeed[seedPos]) % 256;
                int y = (cArray[i].y - iSeed[seedPos + 1] + 256) % 256;
                int z = (cArray[i].z + iSeed[seedPos + 2]) % 256;

                // 2. Cipher Block Chaining (XOR diffusion with previous encrypted pixel)
                x ^= prev.x;
                y ^= prev.y;
                z ^= prev.z;

                cArray[i] = new Vector3Int(x, y, z);
                prev = cArray[i];

                seedPos += 4; // Keeps your 4-byte stride (room to include alpha channel)
            }

            uniqueValueCount = cArray.Distinct().Count();

            return cArray;
        }

        public string VectorToString(Vector3Int[] eV3Data)
        {
            Debug.Log("VectorToString");
            Debug.Log($"eV3DataL: {eV3Data.Length}");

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