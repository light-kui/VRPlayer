using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public class EACTestImageGenerator : EditorWindow
{
    [MenuItem("Tools/生成 360 EAC 标准测试图 (3x2 & 2x3 SBS)")]
    public static void GenerateTestImages()
    {
        // 1. 生成 2D 360 EAC (3x2 横版六宫格，5760x3840，单面 1920x1920)
        Texture2D tex3x2 = RenderEAC3x2(5760, 3840, isRightEye: false);
        SaveTexture(tex3x2, "Assets/Test_360_EAC_3x2.png");
        DestroyImmediate(tex3x2);

        // 2. 生成 3D 左右 360 EAC SBS (左右各一个 2x3 竖版六宫格，总分辨率 7680x5760，单面 1920x1920)
        Texture2D texSBS = RenderEAC2x3SBS(7680, 5760);
        SaveTexture(texSBS, "Assets/Test_360_EAC_SBS_2x3.png");
        DestroyImmediate(texSBS);

        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("生成成功",
            "已生成带方向箭头与标签的 360 EAC 测试图：\n" +
            "1. Assets/Test_360_EAC_3x2.png (5760x3840)\n" +
            "2. Assets/Test_360_EAC_SBS_2x3.png (7680x5760)", "确定");
    }

    private static Texture2D RenderEAC3x2(int width, int height, bool isRightEye)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[width * height];

        int tileW = width / 3;
        int tileH = height / 2;

        for (int py = 0; py < height; py++)
        {
            for (int px = 0; px < width; px++)
            {
                int col = Mathf.Clamp(px / tileW, 0, 2);
                int row = Mathf.Clamp(py / tileH, 0, 1);

                float u = ((px % tileW) + 0.5f) / tileW;
                float v = ((py % tileH) + 0.5f) / tileH;
                float a = Mathf.Tan((u - 0.5f) * Mathf.PI * 0.5f);
                float b = Mathf.Tan((v - 0.5f) * Mathf.PI * 0.5f);

                Vector3 dir = Vector3.forward;
                Color faceTint = Color.gray;
                string label = "";

                if (row == 1) // 上排: Left(-X), Front(+Z), Right(+X)
                {
                    if (col == 0) { dir = new Vector3(-1f, b, a); faceTint = new Color(0.85f, 0.25f, 0.25f); label = "LEFT"; }
                    else if (col == 1) { dir = new Vector3(a, b, 1f); faceTint = new Color(0.25f, 0.75f, 0.35f); label = "FRONT"; }
                    else { dir = new Vector3(1f, b, -a); faceTint = new Color(0.25f, 0.45f, 0.85f); label = "RIGHT"; }
                }
                else // 下排: Bottom(-Y), Back(-Z), Top(+Y)
                {
                    if (col == 0) { dir = new Vector3(b, -1f, -a); faceTint = new Color(0.75f, 0.75f, 0.25f); label = "BOTTOM"; }
                    else if (col == 1) { dir = new Vector3(b, a, -1f); faceTint = new Color(0.75f, 0.25f, 0.75f); label = "BACK"; }
                    else { dir = new Vector3(b, 1f, a); faceTint = new Color(0.25f, 0.80f, 0.80f); label = "TOP"; }
                }

                dir.Normalize();

                float lon = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                float lat = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;

                // 1. 每 15 度精细经纬线
                float lonMod = Mathf.Abs(Mathf.Repeat(lon + 7.5f, 15f) - 7.5f);
                float latMod = Mathf.Abs(Mathf.Repeat(lat + 7.5f, 15f) - 7.5f);
                bool isGrid = (lonMod < 0.18f) || (latMod < 0.18f);

                // 2. 横跨 6 个面的大斜线
                float diag = Mathf.Abs(Mathf.DeltaAngle(lon, -lat * 2f));
                bool isDiagonal = diag < 0.75f;

                // 3. 中心准星圆环
                float centerDist = Mathf.Sqrt(a * a + b * b);
                bool isCenterRing = Mathf.Abs(centerDist - 0.25f) < 0.006f || centerDist < 0.015f;

                Color finalCol = faceTint * 0.55f;
                if (isGrid) finalCol = Color.white;
                if (isCenterRing) finalCol = Color.yellow;
                if (isDiagonal) finalCol = isRightEye ? new Color(0f, 1f, 1f) : new Color(1f, 0.5f, 0f);

                // 4. 绘制面内方向标识：下排(row == 0)按照 YouTube 标准顺时针旋转 90°
                float textU = (row == 0) ? (1f - v) : u;
                float textV = (row == 0) ? u : v;
                if (IsDirectionOverlay(textU, textV, label))
                {
                    finalCol = Color.white;
                }

                pixels[py * width + px] = finalCol;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }

    // 在每个面的中心偏上画一个向上箭头(代表图集+V方向)，中心偏下写面名称
    private static bool IsDirectionOverlay(float u, float v, string label)
    {
        // 1. 向上箭头（位于 u=0.5, v ∈ [0.56, 0.74]）
        float dx = Mathf.Abs(u - 0.5f);
        if (v >= 0.56f && v <= 0.67f && dx <= 0.012f) return true; // 箭杆
        if (v >= 0.67f && v <= 0.74f && dx <= (0.74f - v) * 0.85f) return true; // 箭头三角

        // 2. 英文面名称（位于 v ∈ [0.34, 0.42]，居中排版）
        float charW = 0.036f;
        float charGap = 0.010f;
        float totalW = label.Length * charW + (label.Length - 1) * charGap;
        float startX = 0.5f - totalW * 0.5f;

        if (v >= 0.34f && v <= 0.42f && u >= startX && u <= startX + totalW)
        {
            float relX = u - startX;
            int charIdx = Mathf.FloorToInt(relX / (charW + charGap));
            float localU = (relX - charIdx * (charW + charGap)) / charW;
            float localV = (v - 0.34f) / 0.08f;

            if (charIdx >= 0 && charIdx < label.Length && localU >= 0f && localU <= 1f)
            {
                return SampleBitmapChar(label[charIdx], localU, localV);
            }
        }
        return false;
    }

    // 5x7 极简点阵字体采样
    private static readonly Dictionary<char, string[]> FontGlyphs = new Dictionary<char, string[]>
    {
        { 'L', new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" } },
        { 'E', new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" } },
        { 'F', new[] { "11111", "10000", "10000", "11110", "10000", "10000", "10000" } },
        { 'T', new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" } },
        { 'R', new[] { "11110", "10001", "10001", "11110", "10100", "10010", "10001" } },
        { 'I', new[] { "11111", "00100", "00100", "00100", "00100", "00100", "11111" } },
        { 'G', new[] { "01110", "10001", "10000", "10111", "10001", "10001", "01110" } },
        { 'H', new[] { "10001", "10001", "10001", "11111", "10001", "10001", "10001" } },
        { 'N', new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" } },
        { 'O', new[] { "01110", "10001", "10001", "10001", "10001", "10001", "01110" } },
        { 'B', new[] { "11110", "10001", "10001", "11110", "10001", "10001", "11110" } },
        { 'M', new[] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" } },
        { 'A', new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" } },
        { 'C', new[] { "01110", "10001", "10000", "10000", "10000", "10001", "01110" } },
        { 'K', new[] { "10001", "10010", "10100", "11000", "10100", "10010", "10001" } },
        { 'P', new[] { "11110", "10001", "10001", "11110", "10000", "10000", "10000" } }
    };

    // 5x7 极简点阵字体采样（兼容 C# 7.3，零 GC 分配）
    private static bool SampleBitmapChar(char c, float u, float v)
    {
        string[] glyph;
        if (!FontGlyphs.TryGetValue(c, out glyph))
        {
            return false;
        }

        int col = Mathf.Clamp(Mathf.FloorToInt(u * 5f), 0, 4);
        int row = Mathf.Clamp(Mathf.FloorToInt((1f - v) * 7f), 0, 6);
        return glyph[row][col] == '1';
    }

    private static Texture2D RenderEAC2x3SBS(int totalWidth, int totalHeight)
    {
        int eyeW = totalWidth / 2;
        int eyeH = totalHeight;

        Texture2D left3x2 = RenderEAC3x2(eyeH, eyeW, isRightEye: false);
        Texture2D right3x2 = RenderEAC3x2(eyeH, eyeW, isRightEye: true);

        Color32[] leftSrc = left3x2.GetPixels32();
        Color32[] rightSrc = right3x2.GetPixels32();

        Texture2D sbsTex = new Texture2D(totalWidth, totalHeight, TextureFormat.RGBA32, false);
        Color32[] dst = new Color32[totalWidth * totalHeight];

        for (int y3 = 0; y3 < eyeW; y3++)
        {
            for (int x3 = 0; x3 < eyeH; x3++)
            {
                int x2 = (eyeW - 1) - y3;
                int y2 = x3;

                dst[y2 * totalWidth + x2] = leftSrc[y3 * eyeH + x3];
                dst[y2 * totalWidth + (eyeW + x2)] = rightSrc[y3 * eyeH + x3];
            }
        }

        DestroyImmediate(left3x2);
        DestroyImmediate(right3x2);

        sbsTex.SetPixels32(dst);
        sbsTex.Apply();
        return sbsTex;
    }

    private static void SaveTexture(Texture2D tex, string path)
    {
        byte[] bytes = tex.EncodeToPNG();
        File.WriteAllBytes(path, bytes);
        Debug.Log($"[EACTest] 已保存高清测试图: {path}");
    }
}
