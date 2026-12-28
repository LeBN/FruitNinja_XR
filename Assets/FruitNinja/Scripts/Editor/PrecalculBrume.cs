#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Calcule la brume d'une scène une fois pour toutes, comme l'éclairage précalculé : la lune, le décor et la
/// clairière ne bougent pas. Le résultat est une texture 3D (direction du regard × distance) enregistrée en PNG,
/// que le décor lit pendant le jeu (BrumeHauteur.hlsl). À relancer si le décor ou les réglages de la brume changent.
/// </summary>
public static class PrecalculBrume
{
    const string Dossier = "Assets/FruitNinja/Textures/Brume", Calcul = "Assets/FruitNinja/Scripts/Editor/PrecalculBrume.compute";
    const int CoteSol = 320;
    const float ZoneSol = 280f;             // côté de la carte du relief (m)
    static readonly string[] Sols = { "Ground_", "TSI_BG_", "Sol" };

    [MenuItem("Fruity Ninja/Recalculer la brume de la scène ouverte")]
    public static void SceneOuverte()
    {
        var brume = Object.FindAnyObjectByType<Brume>();
        if (brume == null) { Debug.LogWarning("[Brume] pas de composant Brume dans la scène"); return; }
        Calculer(brume);
        EditorSceneManager.MarkSceneDirty(brume.gameObject.scene);
    }

    public static void Calculer(Brume b)
    {
        Directory.CreateDirectory(Dossier);
        // Le menu et le jeu en low poly ont le même décor : ils partagent la même texture
        string chemin = b.volume != null ? AssetDatabase.GetAssetPath(b.volume) : $"{Dossier}/Tex_Brume_{b.gameObject.scene.name}.png";
        Vector3Int taille = b.precision;
        Vector3 yeux = b.transform.position;
        yeux.y = b.altitudeSol + Brume.Yeux;

        var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>(Calcul);
        Texture2D sol = CarteDuSol(yeux);
        RenderTexture ombre = OmbreDeLune(cs, yeux, b);
        var sortie = new ComputeBuffer(taille.x * taille.y * taille.z, 16);

        cs.SetVector("_Yeux", new Vector4(yeux.x, yeux.y, yeux.z, b.altitudeSol));
        cs.SetVector("_Portee", new Vector4(Brume.Pres, Brume.Loin, Brume.Pente, 0f));
        cs.SetVector("_Voile", new Vector4(b.voile, b.hauteurVoile, 0f, 0f));
        cs.SetVector("_Proche", new Vector4(b.epaisseurNappe, b.clairiere.x, b.clairiere.y, b.bourrelets.x));
        cs.SetVector("_Banc", new Vector4(b.epaisseurBanc, b.banc.x, b.banc.y, b.bourrelets.y));
        cs.SetVector("_Nuage", new Vector4(b.densite, b.relief, b.effilochage, b.graine));
        cs.SetVector("_Ciel", Avec(b.ciel.linear, b.forceCiel));
        cs.SetVector("_Lune", b.lune.linear);
        cs.SetVector("_LuneProche", b.luneProche.linear);
        cs.SetVector("_VersLune", Avec(b.directionLune.normalized, b.forceLune));
        cs.SetTexture(0, "_Sol", sol);
        cs.SetVector("_SolZone", new Vector4(yeux.x, yeux.z, ZoneSol, 0f));
        cs.SetTexture(0, "_Ombre", ombre);
        cs.SetBuffer(0, "_Sortie", sortie);
        for (int ligne = 0; ligne < taille.y; ligne++)          // ligne par ligne : la carte graphique garde la main
        {
            cs.SetInts("_Taille", taille.x, taille.y, taille.z, ligne);
            cs.Dispatch(0, Mathf.CeilToInt(taille.x / 32f), 1, 1);
            if (ligne % 8 == 7) GL.Flush();
        }
        var valeurs = new Vector4[sortie.count];
        sortie.GetData(valeurs);
        sortie.Release();
        ombre.Release();
        Object.DestroyImmediate(sol);

        Enregistrer(valeurs, taille, chemin);
        b.volume = AssetDatabase.LoadAssetAtPath<Texture3D>(chemin);
        EditorUtility.SetDirty(b);
        b.Appliquer();
        Debug.Log($"[Brume] {chemin} : {(b.volume != null ? $"{b.volume.width} × {b.volume.height} × {b.volume.depth}" : "ÉCHEC de l'import")}");
    }

    static Vector4 Avec(Vector4 v, float w) { v.w = w; return v; }

    /// <summary>PNG : une tranche par distance, de haut en bas ; couleur en racine sRGB, transparence restante dans l'alpha.</summary>
    static void Enregistrer(Vector4[] v, Vector3Int t, string chemin)
    {
        var image = new Texture2D(t.x, t.y * t.z, TextureFormat.RGBA32, false, false);
        var pixels = new Color32[v.Length];
        var hasard = new System.Random(5);
        for (int k = 0; k < t.z; k++)
            for (int j = 0; j < t.y; j++)
                for (int i = 0; i < t.x; i++)
                {
                    Vector4 c = v[(k * t.y + j) * t.x + i];
                    byte Octet(float x) => (byte)Mathf.Clamp(Mathf.FloorToInt(x * 255f + (float)hasard.NextDouble()), 0, 255);     // arrondi au hasard : pas de bandes
                    byte Couleur(float x) => Octet(Mathf.LinearToGammaSpace(Mathf.Clamp01(x / Brume.Echelle)));
                    pixels[((t.z - 1 - k) * t.y + j) * t.x + i] = new Color32(Couleur(c.x), Couleur(c.y), Couleur(c.z), Octet(c.w));
                }
        image.SetPixels32(pixels);
        File.WriteAllBytes(chemin, image.EncodeToPNG());
        Object.DestroyImmediate(image);
        AssetDatabase.ImportAsset(chemin);

        var imp = (TextureImporter)AssetImporter.GetAtPath(chemin);
        var r = new TextureImporterSettings();
        imp.ReadTextureSettings(r);
        r.textureShape = TextureImporterShape.Texture3D;
        r.flipbookColumns = 1;
        r.flipbookRows = t.z;
        r.mipmapEnabled = false;
        r.sRGBTexture = true;
        r.alphaSource = TextureImporterAlphaSource.FromInput;
        r.alphaIsTransparency = false;
        r.npotScale = TextureImporterNPOTScale.None;
        r.filterMode = FilterMode.Bilinear;
        r.wrapModeU = TextureWrapMode.Repeat;
        r.wrapModeV = r.wrapModeW = TextureWrapMode.Clamp;
        imp.SetTextureSettings(r);
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 8192;
        imp.SaveAndReimport();
    }

    /// <summary>Altitude du sol autour du joueur : réelle, et adoucie (la brume suit les grandes formes du terrain).</summary>
    static Texture2D CarteDuSol(Vector3 centre)
    {
        var colliders = new List<Collider>();
        var ajoutes = new List<Collider>();
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || r.bounds.size.x < 12f || !System.Array.Exists(Sols, n => r.name.StartsWith(n))) continue;
            if (!r.TryGetComponent(out Collider c)) ajoutes.Add(c = r.gameObject.AddComponent<MeshCollider>());
            colliders.Add(c);
        }
        Physics.SyncTransforms();
        var reel = new float[CoteSol * CoteSol];
        for (int j = 0; j < CoteSol; j++)
            for (int i = 0; i < CoteSol; i++)
            {
                var rayon = new Ray(new Vector3(centre.x + ((i + .5f) / CoteSol - .5f) * ZoneSol, 150f, centre.z + ((j + .5f) / CoteSol - .5f) * ZoneSol), Vector3.down);
                float y = 0f;
                foreach (var c in colliders) if (c.Raycast(rayon, out var touche, 300f)) y = Mathf.Max(y, touche.point.y);
                reel[j * CoteSol + i] = y;
            }
        foreach (var c in ajoutes) Object.DestroyImmediate(c);

        var doux = (float[])reel.Clone();
        for (int passe = 0; passe < 3; passe++) doux = Flou(doux, 3);
        var pixels = new Vector2[reel.Length];
        for (int i = 0; i < reel.Length; i++) pixels[i] = new Vector2(reel[i], doux[i]);
        var t = new Texture2D(CoteSol, CoteSol, TextureFormat.RGFloat, false, true) { wrapMode = TextureWrapMode.Clamp };
        t.SetPixelData(pixels, 0);
        t.Apply();
        return t;
    }

    static float[] Flou(float[] s, int rayon)
    {
        float[] Sens(float[] e, int dx, int dy)
        {
            var r = new float[e.Length];
            for (int j = 0; j < CoteSol; j++)
                for (int i = 0; i < CoteSol; i++)
                {
                    float somme = 0f;
                    for (int k = -rayon; k <= rayon; k++)
                        somme += e[Mathf.Clamp(j + k * dy, 0, CoteSol - 1) * CoteSol + Mathf.Clamp(i + k * dx, 0, CoteSol - 1)];
                    r[j * CoteSol + i] = somme / (2 * rayon + 1);
                }
            return r;
        }
        return Sens(Sens(s, 1, 0), 0, 1);
    }

    /// <summary>Le décor vu depuis la lune : dit quels endroits de la brume sont dans l'ombre d'un arbre.</summary>
    static RenderTexture OmbreDeLune(ComputeShader cs, Vector3 yeux, Brume b)
    {
        const float DemiCote = 70f, Recul = 220f, Pres = 1f, Loin = 440f;
        var cam = new GameObject("CamLune").AddComponent<Camera>();
        cam.enabled = false;
        cam.orthographic = true;
        cam.orthographicSize = DemiCote;
        cam.aspect = 1f;
        cam.nearClipPlane = Pres;
        cam.farClipPlane = Loin;
        cam.cullingMask = ~LayerMask.GetMask("UI", "Sliceable");
        Transform t = cam.transform;
        t.position = yeux + b.directionLune.normalized * Recul;
        t.rotation = Quaternion.LookRotation(-b.directionLune.normalized);
        var rt = new RenderTexture(4096, 4096, 32, RenderTextureFormat.Depth);
        cam.targetTexture = rt;
        cam.Render();
        cs.SetVector("_OmbreDroite", Avec(t.right, Vector3.Dot(t.position, t.right)));
        cs.SetVector("_OmbreHaut", Avec(t.up, Vector3.Dot(t.position, t.up)));
        cs.SetVector("_OmbreAvant", Avec(t.forward, Vector3.Dot(t.position, t.forward)));
        cs.SetVector("_OmbreZone", new Vector4(DemiCote, Pres, Loin, b.ombreArbres));
        cam.targetTexture = null;
        Object.DestroyImmediate(cam.gameObject);
        return rt;
    }
}

/// <summary>Bouton sous les réglages du composant Brume.</summary>
[CustomEditor(typeof(Brume))]
public class InspecteurBrume : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        if (GUILayout.Button("Recalculer la brume de cette scène", GUILayout.Height(28f))) PrecalculBrume.SceneOuverte();
    }
}
#endif
