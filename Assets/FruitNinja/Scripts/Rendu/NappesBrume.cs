using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Construit les rideaux de brume autour du départ du joueur (shader NappesBrume) : un seul maillage, un seul
/// draw call, du plus loin au plus proche. Moitié moins de rideaux sur Quest, où la transparence coûte cher.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class NappesBrume : MonoBehaviour
{
    static readonly float[] RayonsPC = { 46f, 33f, 24f, 17.5f, 12.5f, 9f, 6.5f };
    static readonly float[] RayonsQuest = { 40f, 24f, 14f, 8f };
    const int Segments = 96, Etages = 3;

#if UNITY_EDITOR
    /// <summary>Aperçu de la version Quest dans l'éditeur PC.</summary>
    public static bool ForcerQuest;
#else
    const bool ForcerQuest = false;
#endif

    Mesh maillage;

    void OnEnable()
    {
        var rayons = PlatformFx.IsQuest || ForcerQuest ? RayonsQuest : RayonsPC;
        var pos = new List<Vector3>();
        var uv = new List<Vector3>();
        var tri = new List<int>();
        foreach (float r in rayons)
        {
            int debut = pos.Count;
            for (int s = 0; s <= Segments; s++)
            {
                float a = s * 2f * Mathf.PI / Segments;
                for (int e = 0; e <= Etages; e++)
                {
                    pos.Add(new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r));
                    uv.Add(new Vector3((float)s / Segments, (float)e / Etages, r));
                }
            }
            const int n = Etages + 1;
            for (int s = 0; s < Segments; s++)
                for (int e = 0; e < Etages; e++)
                {
                    int i = debut + s * n + e;
                    tri.AddRange(new[] { i, i + 1, i + n, i + 1, i + n + 1, i + n });
                }
        }
        maillage = new Mesh { name = "NappesBrume", hideFlags = HideFlags.HideAndDontSave };
        maillage.SetVertices(pos);
        maillage.SetUVs(0, uv);
        maillage.SetTriangles(tri, 0);
        maillage.bounds = new Bounds(Vector3.up * 5f, new Vector3(100f, 12f, 100f));   // la hauteur est donnée par le shader
        GetComponent<MeshFilter>().sharedMesh = maillage;

        var mat = GetComponent<MeshRenderer>().sharedMaterial;
        bool profondeur = GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp && urp.supportsCameraDepthTexture;
        if (mat != null) CoreUtils.SetKeyword(mat, "_BORDS_DOUX", profondeur);
    }

    void OnDisable()
    {
        GetComponent<MeshFilter>().sharedMesh = null;
        CoreUtils.Destroy(maillage);
    }
}
