using System;
using UnityEngine;
using UnityEngine.UI;

namespace Evernorth.ColourCodes
{
    public class Texture
    {
        public Image image;
        public Material material;
        public Texture2D texture;
        public Vector3Int[] dataStream;

        public Texture(Image image, Vector3Int[] dataStream)
        {
            this.image = image;
            this.dataStream = dataStream;
        }

        public Texture2D CreateTexture()
        {
            // CeilToInt guarantees sqrScale * sqrScale is ALWAYS >= dataStream.Length (never truncates!)
            int sqrScale = Mathf.CeilToInt(Mathf.Sqrt(dataStream.Length));
            if (sqrScale < 1) sqrScale = 1;

            if (image != null)
                image.rectTransform.sizeDelta = new Vector2(sqrScale, sqrScale);

            // linear: true prevents Unity sRGB gamma curves from altering raw RGB byte values
            texture = new Texture2D(sqrScale, sqrScale, TextureFormat.RGBA32, mipChain: false, linear: true);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.anisoLevel = 0;

            Color32[] pixels = new Color32[sqrScale * sqrScale];
            int i = 0;

            // Iterate top-to-bottom (bY: sqrScale - 1 down to 0) and right-to-left (bX: sqrScale - 1 down to 0)
            // using 0-based indices so every pixel in [0..sqrScale-1] is written cleanly without out-of-bounds.
            for (int bY = sqrScale - 1; bY >= 0; bY--)
            {
                int rowOffset = bY * sqrScale;
                for (int bX = sqrScale - 1; bX >= 0; bX--)
                {
                    if (i < dataStream.Length)
                    {
                        // Alpha = 255 marks an active encrypted payload pixel
                        pixels[rowOffset + bX] = new Color32(
                            (byte)dataStream[i].x,
                            (byte)dataStream[i].y,
                            (byte)dataStream[i].z,
                            255);
                        i++;
                    }
                    else
                    {
                        // Alpha = 0 marks unused padding so GetPixel() knows exactly where the payload terminates
                        pixels[rowOffset + bX] = new Color32(0, 0, 0, 0);
                    }
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            return texture;
        }

        public void Save_Texture2D(in Texture2D tex, string path)
        {
            byte[] bytes = tex.EncodeToPNG();
            System.IO.File.WriteAllBytes(path, bytes);
        }
    }
}