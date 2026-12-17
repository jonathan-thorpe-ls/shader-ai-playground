using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ModelImporter.SceneTests
{
    /// <summary>
    /// The per-pixel front of model importer phase 2 (M9b), rendered: the frost graph that
    /// <c>ShaderGraphWriter.Front</c> wrote, on a quad whose UV1.x (the static channel the
    /// graph reads) runs from 0 to 1 across. Its rim, 4c(1 - c), is brightest half a width
    /// behind the position and dark a width behind it and ahead of it; a position written
    /// through a property block, as the Material Property Control Slot writes it, moves it.
    /// </summary>
    public sealed class FieldLookRenderTests
    {
        private const string FrostGraphPath = "Assets/Scenes/ModelImporter/FieldFrost.shadergraph";
        private const int Size = 256;
        private readonly List<Object> _owned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object owned in _owned)
            {
                if (owned != null)
                    Object.DestroyImmediate(owned);
            }
            _owned.Clear();
        }

        [Test]
        public void FrostRim_IsHalfAWidthBehindThePosition_AndFollowsAPropertyBlock()
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(FrostGraphPath);
            if (shader == null)
                Assert.Ignore($"{FrostGraphPath} is missing: run Sonosthesia > Model Importer > Create Field Shader Graphs.");

            // Only the rim is lit: black surfaces, no glitter, a white rim.
            Material material = new(shader);
            _owned.Add(material);
            material.SetColor("_SkinColor", Color.black);
            material.SetColor("_FrostColor", Color.black);
            material.SetColor("_GlitterColor", Color.black);
            material.SetColor("_RimColor", Color.white);
            material.SetFloat("_FrostPosition", 0.5f);
            material.SetFloat("_FrostWidth", 0.2f);

            // Far from anything else in the open scene.
            Vector3 origin = new(0f, 5000f, 0f);
            GameObject quad = new("Field Quad");
            _owned.Add(quad);
            quad.transform.position = origin;
            Mesh mesh = Quad();
            _owned.Add(mesh);
            quad.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = quad.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;

            GameObject cameraObject = new("Field Camera");
            _owned.Add(cameraObject);
            cameraObject.transform.position = origin + new Vector3(0f, 0f, -5f);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 1f;
            camera.aspect = 1f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;

            float[] row = Render(camera);
            AssertRim(row, 0.5f, 0.2f, "Material position 0.5");

            // A property block, as the slot writes it, overrides the material.
            MaterialPropertyBlock block = new();
            block.SetFloat("_FrostPosition", 0.85f);
            renderer.SetPropertyBlock(block);
            row = Render(camera);
            AssertRim(row, 0.85f, 0.2f, "Block position 0.85");
        }

        private static void AssertRim(float[] row, float position, float width, string label)
        {
            float peak = Sample(row, position - width * 0.5f);
            Assert.That(peak, Is.GreaterThan(0.5f), $"{label}: bright half a width behind the position.");
            Assert.That(Sample(row, position - width * 0.5f - 0.3f * width), Is.LessThan(peak).And.GreaterThan(0.1f),
                $"{label}: dimmer on the flank.");
            Assert.That(Sample(row, position - width - 0.05f), Is.LessThan(0.05f), $"{label}: dark well behind.");
            Assert.That(Sample(row, position + 0.05f), Is.LessThan(0.05f), $"{label}: dark ahead.");
        }

        private static float Sample(float[] row, float field) => row[Mathf.Clamp(Mathf.RoundToInt(field * Size - 0.5f), 0, Size - 1)];

        /// <summary>The brightness of the middle row, one value per column.</summary>
        private float[] Render(Camera camera)
        {
            RenderTexture texture = new(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            camera.targetTexture = texture;
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = texture;
            Texture2D image = new(Size, Size, TextureFormat.RGBA32, false, true);
            image.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            camera.targetTexture = null;
            float[] row = new float[Size];
            for (int column = 0; column < Size; column++)
            {
                Color pixel = image.GetPixel(column, Size / 2);
                row[column] = Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b));
            }
            Object.DestroyImmediate(image);
            texture.Release();
            Object.DestroyImmediate(texture);
            return row;
        }

        /// <summary>A 2 × 2 quad facing -Z, with UV1.x running from 0 on the left to 1 on the right.</summary>
        private static Mesh Quad()
        {
            Mesh mesh = new() { name = "Field Quad" };
            mesh.SetVertices(new List<Vector3>
            {
                new(-1f, -1f, 0f), new(1f, -1f, 0f), new(1f, 1f, 0f), new(-1f, 1f, 0f)
            });
            mesh.SetNormals(new List<Vector3> { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
            mesh.SetTangents(new List<Vector4>
            {
                new(1f, 0f, 0f, 1f), new(1f, 0f, 0f, 1f), new(1f, 0f, 0f, 1f), new(1f, 0f, 0f, 1f)
            });
            mesh.SetUVs(0, new List<Vector2> { new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f) });
            mesh.SetUVs(1, new List<Vector2> { new(0f, 0f), new(1f, 0f), new(1f, 0f), new(0f, 0f) });
            mesh.SetTriangles(new[] { 0, 3, 2, 0, 2, 1 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
