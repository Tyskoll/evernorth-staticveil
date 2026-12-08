using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using static UnityEngine.Rendering.VolumeComponent;

namespace Evernorth.ColourCodes
{
    public class Decrypt
    {
        public IOServer ioServer;

        public Dictionary<Vector3Int, char> ColorToCharKey;
        public Dictionary<char, Vector3Int> CharToColorKey;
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

        // Receive Vector3Int array and assign values to dataStream[]
        // This is just one way of acquiring the data and is sufficient 
        // for proof of concept.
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

        // Retrieve color from KeyPair dictionary based on char Key provided
        Vector3Int ColorLookup(char c)
        {
            try
            {
                CharToColorKey.TryGetValue(c, out colV);
                return colV;
            }
            catch (System.Exception e)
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
                char c = CharLookup(newCArray[i]);
                sb.Append(c);
                dataPos2 += 1;

                if (dataPos2 >= newCArray.Length)
                {
                    isDecrypting = false;
                    isDecrypted = true;
                }
            }

            outputText = sb.ToString();
        }

        // Retrieve char from KeyPair dictionary based on colour Key provided
        char CharLookup(Vector3Int col)
        {
            colV.x = col.x;
            colV.y = col.y;
            colV.z = col.z;

            try
            {
                ColorToCharKey.TryGetValue(colV, out c);
                return c;
            }
            catch (System.Exception e)
            {
                Debug.Log($"character not found for {colV.ToString()}");
            }

            return c;
        }

        public Vector3Int[] Shift(Vector3Int[] cArray)
        {
            if (cArray == null || cArray.Length == 0)
                return cArray;

            int seedPos = 0;

            // Matching Initialization Vector (IV) derived from the start of the cryptographic seed
            Vector3Int prev = new Vector3Int(iSeed[0], iSeed[1], iSeed[2]);

            for (int i = 0; i < cArray.Length; i++)
            {
                if (seedPos + 3 >= iSeed.Length)
                    seedPos = 0;

                // Preserve encrypted pixel before un-XORing so it can chain to the next pixel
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
            Debug.Log("StringToVector");
            isDecrypting = true;

            Vector3Int[] tempV3 = new Vector3Int[s.Length / 3];

            Debug.Log($"s L: {s.Length}\n" +
                $"tempV3 L {tempV3.Length}");

            // Build fast O(1) lookup table for charactersS instead of O(N) IndexOf + string parsing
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

        // To-do:
        // Read pixel colour instead of values from array.
        public void GetPixel()
        {

        }
    }
}