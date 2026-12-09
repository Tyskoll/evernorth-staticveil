using System;
using System.IO;
using UnityEngine;

namespace Evernorth.StaticVeil.Core
{
    public sealed class CarrierTextureData
    {
        public Texture2D Texture;
        public int GridSize;
        public int UniqueVoxels;
        public double ShannonEntropy;
        public byte[] ExtractedCipherBytes;
    }

    public static class Texture
    {
        public static CarrierTextureData BuildCarrierTexture(byte[] cipherBytes)
        {
            int byteCount = cipherBytes?.Length ?? 0;
            int pixelCount = Mathf.Max(1, Mathf.CeilToInt(byteCount / 3f));
            int gridSize = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(pixelCount)));

            var tex = new Texture2D(gridSize, gridSize, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;

            var pixels = new Color32[gridSize * gridSize];
            var seenVoxels = new System.Collections.Generic.HashSet<uint>();
            int[] freq = new int[256];
            int totalSamples = 0;

            for (int p = 0; p < pixels.Length; p++)
            {
                int baseIdx = p * 3;
                bool hasPayload = baseIdx < byteCount;

                byte r = hasPayload ? cipherBytes[baseIdx] : (byte)0;
                byte g = (baseIdx + 1) < byteCount ? cipherBytes[baseIdx + 1] : (byte)0;
                byte b = (baseIdx + 2) < byteCount ? cipherBytes[baseIdx + 2] : (byte)0;
                byte a = hasPayload ? (byte)255 : (byte)0;

                pixels[p] = new Color32(r, g, b, a);

                if (hasPayload)
                {
                    uint voxelKey = ((uint)r << 16) | ((uint)g << 8) | b;
                    seenVoxels.Add(voxelKey);

                    freq[r]++;
                    totalSamples++;
                    if (baseIdx + 1 < byteCount) { freq[g]++; totalSamples++; }
                    if (baseIdx + 2 < byteCount) { freq[b]++; totalSamples++; }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            return new CarrierTextureData
            {
                Texture = tex,
                GridSize = gridSize,
                UniqueVoxels = seenVoxels.Count,
                ShannonEntropy = ComputeShannonEntropy(freq, totalSamples),
                ExtractedCipherBytes = (byte[])(cipherBytes ?? Array.Empty<byte>()).Clone()
            };
        }

        public static CarrierTextureData DecodeCarrierTexture(Texture2D tex, int expectedByteLength = -1)
        {
            if (tex == null) throw new ArgumentNullException(nameof(tex));

            Color32[] pixels = tex.GetPixels32();
            var rawBytes = new System.Collections.Generic.List<byte>(pixels.Length * 3);
            var seenVoxels = new System.Collections.Generic.HashSet<uint>();
            int[] freq = new int[256];
            int totalSamples = 0;

            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c = pixels[i];
                if (c.a == 0) continue;

                rawBytes.Add(c.r);
                rawBytes.Add(c.g);
                rawBytes.Add(c.b);

                uint voxelKey = ((uint)c.r << 16) | ((uint)c.g << 8) | c.b;
                seenVoxels.Add(voxelKey);

                freq[c.r]++;
                freq[c.g]++;
                freq[c.b]++;
                totalSamples += 3;
            }

            byte[] result = rawBytes.ToArray();
            if (expectedByteLength >= 0 && result.Length > expectedByteLength)
            {
                Array.Resize(ref result, expectedByteLength);
            }

            return new CarrierTextureData
            {
                Texture = tex,
                GridSize = tex.width,
                UniqueVoxels = seenVoxels.Count,
                ShannonEntropy = ComputeShannonEntropy(freq, totalSamples),
                ExtractedCipherBytes = result
            };
        }

        public static bool SavePng(Texture2D tex, string filePath)
        {
            if (tex == null || string.IsNullOrWhiteSpace(filePath)) return false;
            byte[] png = tex.EncodeToPNG();
            if (png == null || png.Length == 0) return false;
            File.WriteAllBytes(filePath, png);
            return true;
        }

        public static Texture2D LoadPng(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return null;
            byte[] bytes = File.ReadAllBytes(filePath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes)) return null;
            tex.filterMode = FilterMode.Point;
            return tex;
        }

        public static double ComputeShannonEntropy(int[] counts, int total)
        {
            if (counts == null || total <= 0) return 0.0;
            double entropy = 0.0;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] <= 0) continue;
                double p = (double)counts[i] / total;
                entropy -= p * Math.Log(p, 2.0);
            }
            return entropy;
        }
    }
}