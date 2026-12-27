#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    /// <summary>Creates a thin, textured silhouette from a readable icon texture.</summary>
    public static class IconCutoutMeshGenerator
    {
        public const float AlphaCutoff = .35f;

        public static Mesh CreateMesh(Texture2D texture, string assetName)
        {
            if (texture == null || !texture.isReadable)
                throw new ArgumentException("A readable icon texture is required.", nameof(texture));

            const int columns = 64;
            float aspect = (float)texture.width / texture.height;
            int rows = Mathf.Clamp(Mathf.RoundToInt(columns / aspect), 16, 96);
            var alpha = new byte[columns * rows];
            var edgeUv = new Vector2[columns * rows];
            var pixels = texture.GetPixels32();
            for (int y = 0; y < texture.height; y++)
            for (int x = 0; x < texture.width; x++)
            {
                int cell = (y * rows / texture.height) * columns + x * columns / texture.width;
                byte a = pixels[y * texture.width + x].a;
                if (a <= alpha[cell]) continue;
                alpha[cell] = a;
                edgeUv[cell] = new Vector2((x + .5f) / texture.width, (y + .5f) / texture.height);
            }

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            // The shared character prefab scales X by 1.5 and Y by 3.
            // Compensate in local space to retain the icon's aspect ratio in the scene.
            float width = 2f * aspect;
            const float depth = .04f;
            int cutoff = Mathf.CeilToInt(AlphaCutoff * 255f);
            bool Filled(int x, int y) => x >= 0 && y >= 0 && x < columns && y < rows && alpha[y * columns + x] >= cutoff;
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
                triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
            }
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                if (!Filled(x, y)) continue;
                float u0 = (float)x / columns, u1 = (float)(x + 1) / columns;
                float v0 = (float)y / rows, v1 = (float)(y + 1) / rows;
                float x0 = (u0 - .5f) * width, x1 = (u1 - .5f) * width;
                float y0 = v0 - .5f, y1 = v1 - .5f;
                var a = new Vector2(u0, v0); var b = new Vector2(u1, v0);
                var c = new Vector2(u1, v1); var d = new Vector2(u0, v1);
                var edge = edgeUv[y * columns + x];
                Quad(new Vector3(x0,y0,depth), new Vector3(x1,y0,depth), new Vector3(x1,y1,depth), new Vector3(x0,y1,depth), a,b,c,d);
                Quad(new Vector3(x0,y1,-depth), new Vector3(x1,y1,-depth), new Vector3(x1,y0,-depth), new Vector3(x0,y0,-depth), d,c,b,a);
                if (!Filled(x-1,y)) Quad(new Vector3(x0,y0,-depth), new Vector3(x0,y0,depth), new Vector3(x0,y1,depth), new Vector3(x0,y1,-depth), edge,edge,edge,edge);
                if (!Filled(x+1,y)) Quad(new Vector3(x1,y0,depth), new Vector3(x1,y0,-depth), new Vector3(x1,y1,-depth), new Vector3(x1,y1,depth), edge,edge,edge,edge);
                if (!Filled(x,y-1)) Quad(new Vector3(x0,y0,depth), new Vector3(x0,y0,-depth), new Vector3(x1,y0,-depth), new Vector3(x1,y0,depth), edge,edge,edge,edge);
                if (!Filled(x,y+1)) Quad(new Vector3(x0,y1,-depth), new Vector3(x0,y1,depth), new Vector3(x1,y1,depth), new Vector3(x1,y1,-depth), edge,edge,edge,edge);
            }
            if (vertices.Count == 0) throw new InvalidOperationException("The icon has no pixels above the alpha cutoff.");
            var mesh = new Mesh { name = assetName };
            if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        public static Material CreateMaterial(Texture2D texture, string assetName)
        {
            var shader = Shader.Find("Standard");
            if (shader == null) throw new InvalidOperationException("The project's Standard shader is unavailable.");
            var material = new Material(shader) { name = assetName, renderQueue = 2450 };
            material.SetTexture("_MainTex", texture);
            material.SetColor("_Color", Color.white);
            material.SetFloat("_Mode", 1f);
            material.SetFloat("_Cutoff", AlphaCutoff);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Glossiness", 0f);
            material.SetInt("_SrcBlend", (int)BlendMode.One);
            material.SetInt("_DstBlend", (int)BlendMode.Zero);
            material.SetInt("_ZWrite", 1);
            material.EnableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetOverrideTag("RenderType", "TransparentCutout");
            return material;
        }
    }
}
#endif
