#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Remplit la table CouleursJus : pour chaque prefab de fruit, couleur vive de la texture qui couvre la
/// plus grande surface du maillage. Pour la pastèque et l'avocat, c'est la couleur de la chair, pas de la peau. Les couleurs déjà présentes sont remplacées.
/// </summary>
public static class CalculCouleursJus
{
    const string Chemin = "Assets/FruitNinja/Resources/" + CouleursJus.Nom + ".asset";

    // Peau très différente de l'intérieur : couleur de la chair
    static readonly Dictionary<string, Color> Chair = new Dictionary<string, Color>
    {
        { "Fruit_Pasteque", new Color(0.93f, 0.17f, 0.22f) },
        { "Fruit_Avocat", new Color(0.72f, 0.82f, 0.32f) },
    };

    [MenuItem("Fruity Ninja/Calculer les couleurs du jus")]
    public static void Calculer()
    {
        var table = AssetDatabase.LoadAssetAtPath<CouleursJus>(Chemin);
        if (table == null)
        {
            table = ScriptableObject.CreateInstance<CouleursJus>();
            AssetDatabase.CreateAsset(table, Chemin);
        }
        table.fruits.Clear();
        var textures = new Dictionary<Texture, Texture2D>();
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/FruitNinja/Prefabs/Fruits" }))
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (!prefab.TryGetComponent(out MeshFilter mf) || !prefab.TryGetComponent(out MeshRenderer mr) || mf.sharedMesh == null) continue;
            var mat = mr.sharedMaterial;
            var tex = mat != null && mat.HasProperty("_MainTex") ? mat.mainTexture : null;
            if (tex == null || table.fruits.Any(e => e.maillage == mf.sharedMesh)) continue;
            if (!textures.TryGetValue(tex, out var lisible)) textures[tex] = lisible = Lire(tex);
            var c = Chair.TryGetValue(prefab.name, out var chair) ? chair : Dominante(mf.sharedMesh, lisible);
            table.fruits.Add(new CouleursJus.Entree { nom = prefab.name, maillage = mf.sharedMesh, couleur = c });
            Debug.Log($"[Jus] {prefab.name} : #{ColorUtility.ToHtmlStringRGB(c)}");
        }
        foreach (var t in textures.Values) Object.DestroyImmediate(t);
        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssets();
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    // Copie lisible du fichier d'origine : le réglage d'import de la texture n'est pas modifié
    static Texture2D Lire(Texture t)
    {
        var copie = new Texture2D(2, 2);
        copie.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(t)));
        return copie;
    }

    static float Saturation(Vector3 c)
    {
        float max = Mathf.Max(c.x, Mathf.Max(c.y, c.z)), min = Mathf.Min(c.x, Mathf.Min(c.y, c.z));
        return max > 0f ? (max - min) / max : 0f;
    }

    static Color Dominante(Mesh m, Texture2D tex)
    {
        var v = m.vertices;
        var uv = m.uv;
        var tri = m.triangles;
        var aires = new Dictionary<Vector3Int, (float aire, Vector3 somme)>();
        for (int i = 0; i < tri.Length; i += 3)
        {
            float aire = Vector3.Cross(v[tri[i + 1]] - v[tri[i]], v[tri[i + 2]] - v[tri[i]]).magnitude;
            Vector2 p = (uv[tri[i]] + uv[tri[i + 1]] + uv[tri[i + 2]]) / 3f;
            Color c = tex.GetPixelBilinear(p.x, p.y);
            var cle = new Vector3Int((int)(c.r * 7.99f), (int)(c.g * 7.99f), (int)(c.b * 7.99f));   // teintes proches regroupées
            aires.TryGetValue(cle, out var a);
            aires[cle] = (a.aire + aire, a.somme + new Vector3(c.r, c.g, c.b) * aire);
        }
        // Les teintes vives comptent plus que les beiges et les gris (banane : jaune de la peau, pas le crème des bouts)
        var g = aires.Values.OrderByDescending(a => a.aire * (0.1f + Saturation(a.somme / a.aire))).First();
        var r = g.somme / g.aire;
        return new Color(r.x, r.y, r.z, 1f);
    }
}
#endif
