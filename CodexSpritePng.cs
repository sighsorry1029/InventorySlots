using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace InventorySlots;

internal static class CodexSpritePng
{
    // Native and provider textures may be unreadable. Read only the sprite's part of the atlas.
    internal static byte[] Encode(Sprite sprite)
    {
        int width = Mathf.RoundToInt(sprite.rect.width), height = Mathf.RoundToInt(sprite.rect.height);
        var texture = sprite.texture;
        var rect = sprite.rect;
        var uv = sprite.uv;
        if (sprite.packed)
        {
            var min = Vector2.one;
            var max = Vector2.zero;
            foreach (var point in uv) { min = Vector2.Min(min, point); max = Vector2.Max(max, point); }
            rect = Rect.MinMaxRect(Mathf.Floor(min.x * texture.width), Mathf.Floor(min.y * texture.height),
                Mathf.Ceil(max.x * texture.width), Mathf.Ceil(max.y * texture.height));
        }
        var image = ReadRegion(texture, rect, false);
        Texture2D? unpacked = null;
        try
        {
            var alpha = sprite.associatedAlphaSplitTexture;
            if (alpha != null)
            {
                var mask = ReadRegion(alpha, rect, true);
                try
                {
                    var colors = image.GetPixels32();
                    var opacity = mask.GetPixels32();
                    for (int i = 0; i < colors.Length; i++) colors[i].a = opacity[i].r;
                    image.SetPixels32(colors);
                }
                finally { Object.Destroy(mask); }
            }
            if (!sprite.packed) return ImageConversion.EncodeToPNG(image);

            // The mesh maps original sprite pixels to atlas UVs even for trimmed, tight or rotated sprites.
            var vertices = sprite.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = vertices[i] * sprite.pixelsPerUnit + sprite.pivot;
                uv[i] = new Vector2(uv[i].x * texture.width - rect.x, uv[i].y * texture.height - rect.y);
            }
            var pixels = Unpack(width, height, vertices, uv, sprite.triangles, image.GetPixels32(), image.width, image.height);
            unpacked = new Texture2D(width, height, TextureFormat.RGBA32, false);
            unpacked.SetPixels32(pixels);
            return ImageConversion.EncodeToPNG(unpacked);
        }
        finally
        {
            if (unpacked != null) Object.Destroy(unpacked);
            Object.Destroy(image);
        }
    }

    private static Texture2D ReadRegion(Texture source, Rect region, bool linear)
    {
        int w = Mathf.RoundToInt(region.width), h = Mathf.RoundToInt(region.height);
        var previous = RenderTexture.active;
        bool previousSrgb = GL.sRGBWrite;
        var target = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32,
            linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
        Texture2D? image = null;
        try
        {
            GL.sRGBWrite = !linear && QualitySettings.activeColorSpace == ColorSpace.Linear;
            Graphics.Blit(source, target, new Vector2(region.width / source.width, region.height / source.height),
                new Vector2(region.x / source.width, region.y / source.height));
            RenderTexture.active = target;
            image = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
            image.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            return image;
        }
        catch { if (image != null) Object.Destroy(image); throw; }
        finally
        {
            GL.sRGBWrite = previousSrgb;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
        }
    }

    internal static Color32[] Unpack(int w, int h, Vector2[] vertices, Vector2[] uv, ushort[] triangles,
        Color32[] source, int sourceWidth, int sourceHeight)
    {
        var result = new Color32[w * h];
        for (int t = 0; t < triangles.Length; t += 3)
        {
            int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
            var origin = vertices[a];
            var ab = vertices[b] - origin;
            var ac = vertices[c] - origin;
            float area = Cross(ab, ac);
            if (Math.Abs(area) < .00001f) continue;
            var min = Vector2.Min(origin, Vector2.Min(vertices[b], vertices[c]));
            var max = Vector2.Max(origin, Vector2.Max(vertices[b], vertices[c]));
            int right = Math.Min(w, Mathf.CeilToInt(max.x)), top = Math.Min(h, Mathf.CeilToInt(max.y));
            for (int y = Math.Max(0, Mathf.FloorToInt(min.y)); y < top; y++)
            for (int x = Math.Max(0, Mathf.FloorToInt(min.x)); x < right; x++)
            {
                var offset = new Vector2(x + .5f, y + .5f) - origin;
                float s = Cross(offset, ac) / area, u = Cross(ab, offset) / area;
                if (s < -.00001f || u < -.00001f || s + u > 1.00001f) continue;
                var sample = uv[a] + (uv[b] - uv[a]) * s + (uv[c] - uv[a]) * u;
                int sx = Mathf.Clamp(Mathf.FloorToInt(sample.x), 0, sourceWidth - 1);
                int sy = Mathf.Clamp(Mathf.FloorToInt(sample.y), 0, sourceHeight - 1);
                result[y * w + x] = source[sy * sourceWidth + sx];
            }
        }
        return result;

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
