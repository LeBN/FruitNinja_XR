#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;

/// <summary>
/// Analyse « ce que la scène demande » au GPU, indépendamment de la carte : depuis la position du joueur,
/// balayage de 360° (12 directions × 3 inclinaisons) avec le champ de vision d'un casque. Pour chaque vue :
/// objets visibles (test du frustum sur les boîtes englobantes), niveau de détail (LOD) choisi selon la
/// taille à l'écran, triangles et sommets, draw calls estimés (un par sous-maillage et matériau, × 2 yeux,
/// + objets qui projettent une ombre dans la distance d'ombre). Totaux de la scène : triangles, textures,
/// maillages. Menu « Fruity Ninja > Analyse > Budget de rendu des scènes de jeu ».
/// Les draw calls réels sont plus bas grâce au SRP Batcher et au Single Pass Instanced : c'est un majorant.
/// </summary>
public static class AnalyseRendu
{
    const float ChampVertical = 96f;     // champ de vision vertical d'un casque (Quest 3 ≈ 96°)
    const float RatioOeil = 0.95f;       // largeur / hauteur d'un œil
    const float HauteurYeux = 1.6f;

    class Vue { public float lacet, tangage; public int objets, appels, appelsOmbres, triangles, sommets; }

    [MenuItem("Fruity Ninja/Analyse/Budget de rendu des scènes de jeu")]
    public static void Analyser()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;   // sinon la scène en cours serait perdue
        var args = Environment.GetCommandLineArgs();
        int ia = Array.IndexOf(args, "-analyseSortie");
        string sortie = ia >= 0 ? args[ia + 1] : Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "Analyse");
        Directory.CreateDirectory(sortie);
        var md = new StringBuilder();
        foreach (var sc in new[] { "Game_ToonScapes", "Game" })
            md.Append(AnalyserScene(sc, sortie));
        File.WriteAllText(Path.Combine(sortie, "analyse_rendu.md"), md.ToString());
        Debug.Log("[ANALYSE] écrit dans " + sortie);
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    static string AnalyserScene(string nom, string sortie)
    {
        var scene = EditorSceneManager.OpenScene($"Assets/FruitNinja/Scenes/{nom}.unity");
        var rig = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == "XR_Rig_Joueur");
        Vector3 oeil = (rig != null ? rig.position : Vector3.zero) + Vector3.up * HauteurYeux;
        var lumiere = RenderSettings.sun != null ? RenderSettings.sun : UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
        float distanceOmbres = QualitySettings.shadowDistance;
        var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        if (urp != null) distanceOmbres = urp.shadowDistance;

        // Renderers actifs, avec leur LOD
        var renderers = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(false))
            .Where(r => r.enabled && r.gameObject.activeInHierarchy && (r is MeshRenderer || r is SkinnedMeshRenderer)).ToList();
        var lodDe = new Dictionary<Renderer, (LODGroup g, int niveau)>();
        foreach (var g in scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<LODGroup>(false)))
        {
            var lods = g.GetLODs();
            for (int i = 0; i < lods.Length; i++)
                foreach (var r in lods[i].renderers) if (r != null) lodDe[r] = (g, i);
        }

        var cam = new GameObject("CamAnalyse").AddComponent<Camera>();
        cam.fieldOfView = ChampVertical;
        cam.aspect = RatioOeil;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 1000f;
        var vues = new List<Vue>();
        foreach (float tangage in new[] { -20f, 0f, 20f })
            for (int k = 0; k < 12; k++)
            {
                float lacet = k * 30f;
                cam.transform.SetPositionAndRotation(oeil, Quaternion.Euler(tangage, lacet, 0));
                var plans = GeometryUtility.CalculateFrustumPlanes(cam);
                var v = new Vue { lacet = lacet, tangage = tangage };
                foreach (var r in renderers)
                {
                    if (!GeometryUtility.TestPlanesAABB(plans, r.bounds)) continue;
                    if (lodDe.TryGetValue(r, out var lod) && NiveauLod(lod.g, oeil) != lod.niveau) continue;
                    var mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh == null) continue;
                    v.objets++;
                    v.triangles += Triangles(mesh);
                    v.sommets += mesh.vertexCount;
                    v.appels += Mathf.Max(mesh.subMeshCount, r.sharedMaterials.Length);
                }
                // Ombres de la lune : objets projetant une ombre dans la distance d'ombre (toutes directions)
                if (lumiere != null && lumiere.shadows != LightShadows.None)
                    foreach (var r in renderers)
                        if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off && Vector3.Distance(r.bounds.center, oeil) - r.bounds.extents.magnitude < distanceOmbres
                            && (!lodDe.TryGetValue(r, out var l2) || NiveauLod(l2.g, oeil) == l2.niveau))
                            v.appelsOmbres += Mathf.Max(1, r.sharedMaterials.Length);
                vues.Add(v);
            }
        UnityEngine.Object.DestroyImmediate(cam.gameObject);

        // Totaux de la scène
        var maillages = new HashSet<Mesh>();
        var textures = new HashSet<Texture>();
        long triTotal = 0;
        foreach (var r in renderers)
        {
            var mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh != null) { maillages.Add(mesh); if (!lodDe.TryGetValue(r, out var l) || l.niveau == 0) triTotal += Triangles(mesh); }
            foreach (var m in r.sharedMaterials)
                if (m != null)
                    foreach (var p in m.GetTexturePropertyNames())
                        if (m.GetTexture(p) is Texture t) textures.Add(t);
        }
        long memTex = textures.Sum(t => Profiler.GetRuntimeMemorySizeLong(t));
        long memMesh = maillages.Sum(m => Profiler.GetRuntimeMemorySizeLong(m));

        var max = vues.OrderByDescending(v => v.triangles).First();
        var moyTri = vues.Average(v => v.triangles);
        var sb = new StringBuilder();
        sb.AppendLine($"## {nom}");
        sb.AppendLine();
        sb.AppendLine($"- renderers actifs : {renderers.Count} ; groupes LOD : {lodDe.Values.Select(x => x.g).Distinct().Count()} ; distance d'ombre : {distanceOmbres:0} m");
        sb.AppendLine($"- triangles de la scène (LOD 0) : {triTotal:N0} ; maillages uniques : {maillages.Count} ({memMesh / 1048576f:0.0} Mo)");
        sb.AppendLine($"- textures utilisées : {textures.Count} ({memTex / 1048576f:0.0} Mo dans l'éditeur, formats PC)");
        sb.AppendLine($"- par vue d'un œil (champ {ChampVertical}°) : triangles moyen {moyTri:N0}, max {max.triangles:N0} (lacet {max.lacet}°, tangage {max.tangage}°) ; draw calls max {vues.Max(v => v.appels)} ; ombres {vues.Max(v => v.appelsOmbres)}");
        sb.AppendLine($"- **par image en VR (2 yeux)** : triangles max ≈ {2 * max.triangles:N0}, draw calls max ≈ {2 * vues.Max(v => v.appels) + vues.Max(v => v.appelsOmbres)} (majorant sans batching)");
        sb.AppendLine();
        sb.AppendLine("| tangage | lacet | objets | triangles (1 œil) | sommets | draw calls (1 œil) |");
        sb.AppendLine("|---|---|---|---|---|---|");
        foreach (var v in vues.Where(v => v.tangage == 0f)) sb.AppendLine($"| {v.tangage}° | {v.lacet}° | {v.objets} | {v.triangles:N0} | {v.sommets:N0} | {v.appels} |");
        sb.AppendLine();
        File.WriteAllText(Path.Combine(sortie, $"analyse_{nom}.csv"), "tangage;lacet;objets;triangles;sommets;draw_calls;draw_calls_ombres\n" +
            string.Join("\n", vues.Select(v => $"{v.tangage};{v.lacet};{v.objets};{v.triangles};{v.sommets};{v.appels};{v.appelsOmbres}")));
        Debug.Log($"[ANALYSE] {nom} : tri max/œil {max.triangles}, draw calls max/œil {vues.Max(v => v.appels)}, textures {memTex / 1048576f:0} Mo");
        return sb.ToString();
    }

    static int Triangles(Mesh m)
    {
        long n = 0;
        for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3;
        return (int)n;
    }

    // Niveau de LOD affiché vu de « oeil » (même calcul que Unity : hauteur relative à l'écran)
    static int NiveauLod(LODGroup g, Vector3 oeil)
    {
        var lods = g.GetLODs();
        float taille = g.size * Mathf.Max(Mathf.Abs(g.transform.lossyScale.x), Mathf.Max(Mathf.Abs(g.transform.lossyScale.y), Mathf.Abs(g.transform.lossyScale.z)));
        float d = Vector3.Distance(g.transform.TransformPoint(g.localReferencePoint), oeil);
        float hauteur = taille / (2f * d * Mathf.Tan(ChampVertical * 0.5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
        for (int i = 0; i < lods.Length; i++) if (hauteur >= lods[i].screenRelativeTransitionHeight) return i;
        return lods.Length;   // plus petit que le dernier seuil : objet masqué
    }
}
#endif
