using System;
using System.Collections.Generic;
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
        public byte[] ExtractedIv;
        public byte[] ExtractedCipherBytes;
    }

    public static class Texture
    {
        /// <summary>
        /// Packs the 20-byte wire header (16B IV + 4B uint32 length) and cipher bytes
        /// into an RGBA32 square texture in top-to-bottom, left-to-right raster order
        /// so PNG pixels match HTML5 Canvas coordinates 1:1.
        /// </summary>
        public static CarrierTextureData BuildCarrierTexture(byte[] framedCarrierBytes)
        {
            int byteCount = framedCarrierBytes?.Length ?? 0;
            int pixelCount = Mathf.Max(1, Mathf.CeilToInt(byteCount / 3f));
            int gridSize = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(pixelCount)));

            var tex = new Texture2D(gridSize, gridSize, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;

            var pixels = new Color32[gridSize * gridSize];
            var seenVoxels = new HashSet<uint>();
            int[] freq = new int[256];
            int totalSamples = 0;

            for (int p = 0; p < pixels.Length; p++)
            {
                int baseIdx = p * 3;
                bool hasPayload = baseIdx < byteCount;

                byte r = hasPayload ? framedCarrierBytes[baseIdx] : (byte)0;
                byte g = (baseIdx + 1) < byteCount ? framedCarrierBytes[baseIdx + 1] : (byte)0;
                byte b = (baseIdx + 2) < byteCount ? framedCarrierBytes[baseIdx + 2] : (byte)0;
                byte a = hasPayload ? (byte)255 : (byte)0;

                // Map top-to-bottom scanline p into Unity's bottom-up Color32[] buffer
                int row = p / gridSize;
                int col = p % gridSize;
                int unityIndex = (gridSize - 1 - row) * gridSize + col;
                pixels[unityIndex] = new Color32(r, g, b, a);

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

            Encrypt.TryUnpackWireFrame(framedCarrierBytes, out byte[] iv, out byte[] cipherBytes, out _);

            return new CarrierTextureData
            {
                Texture = tex,
                GridSize = gridSize,
                UniqueVoxels = seenVoxels.Count,
                ShannonEntropy = ComputeShannonEntropy(freq, totalSamples),
                ExtractedIv = iv ?? Array.Empty<byte>(),
                ExtractedCipherBytes = cipherBytes ?? (byte[])(framedCarrierBytes ?? Array.Empty<byte>()).Clone()
            };
        }

        public static CarrierTextureData DecodeCarrierTexture(Texture2D tex)
        {
            if (tex == null) throw new ArgumentNullException(nameof(tex));

            int w = tex.width;
            int h = tex.height;
            Color32[] pixels = tex.GetPixels32();
            var rawBytes = new List<byte>(pixels.Length * 3);
            var seenVoxels = new HashSet<uint>();
            int[] freq = new int[256];
            int totalSamples = 0;

            for (int row = 0; row < h; row++)
            {
                int unityRowBase = (h - 1 - row) * w;
                for (int col = 0; col < w; col++)
                {
                    Color32 c = pixels[unityRowBase + col];
                    if (c.a == 0) goto DoneReading;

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
            }

        DoneReading:
            byte[] allBytes = rawBytes.ToArray();
            if (!Encrypt.TryUnpackWireFrame(allBytes, out byte[] iv, out byte[] cipherBytes, out _))
            {
                iv = Array.Empty<byte>();
                cipherBytes = allBytes;
            }

            return new CarrierTextureData
            {
                Texture = tex,
                GridSize = w,
                UniqueVoxels = seenVoxels.Count,
                ShannonEntropy = ComputeShannonEntropy(freq, totalSamples),
                ExtractedIv = iv,
                ExtractedCipherBytes = cipherBytes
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
            tex.wrapMode = TextureWrapMode.Clamp;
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