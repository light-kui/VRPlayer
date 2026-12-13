using UnityEngine;

[RequireComponent(typeof(MeshFilter))]
public class HighResSphereGenerator : MonoBehaviour
{
    [Header("球体分段精度 (推荐 64x64)")]
    public int longitudeSegments = 64; // 经度分段
    public int latitudeSegments = 64;  // 纬度分段

    void Awake()
    {
        GenerateHighResSphere();
    }

    private void GenerateHighResSphere()
    {
        Mesh mesh = new Mesh
        {
            name = "HighResVRSphere"
        };

        int numVertices = (longitudeSegments + 1) * (latitudeSegments + 1);
        Vector3[] vertices = new Vector3[numVertices];
        Vector2[] uv = new Vector2[numVertices];

        int index = 0;
        for (int lat = 0; lat <= latitudeSegments; lat++)
        {
            float v = (float)lat / latitudeSegments;
            float phi = v * Mathf.PI; // 从北极 (0) 到南极 (PI)

            for (int lon = 0; lon <= longitudeSegments; lon++)
            {
                float u = (float)lon / longitudeSegments;
                // 让 u = 0.5 时 theta = 0，直接朝向正前方 Z+ 轴；u = 0 和 u = 1 接缝位于正后方 Z- 轴
                float theta = (u - 0.5f) * 2.0f * Mathf.PI;

                float x = Mathf.Sin(phi) * Mathf.Sin(theta);
                float y = Mathf.Cos(phi);
                float z = Mathf.Sin(phi) * Mathf.Cos(theta);

                vertices[index] = new Vector3(x, y, z) * 0.5f; // 直径为 1，匹配 Scale 50
                uv[index] = new Vector2(u, 1.0f - v);
                index++;
            }
        }

        // 生成内壁三角形索引（顺时针绕序朝向球心）
        int[] triangles = new int[longitudeSegments * latitudeSegments * 6];
        int triIndex = 0;
        for (int lat = 0; lat < latitudeSegments; lat++)
        {
            for (int lon = 0; lon < longitudeSegments; lon++)
            {
                int current = lat * (longitudeSegments + 1) + lon;
                int next = current + longitudeSegments + 1;

                triangles[triIndex++] = current;
                triangles[triIndex++] = current + 1;
                triangles[triIndex++] = next;

                triangles[triIndex++] = current + 1;
                triangles[triIndex++] = next + 1;
                triangles[triIndex++] = next;
            }
        }

        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();

        GetComponent<MeshFilter>().mesh = mesh;
    }
}
