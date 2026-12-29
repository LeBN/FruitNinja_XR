using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Lettres en relief d'un texte TextMeshPro. TextMeshPro calcule toujours la position, la taille et la couleur de chaque
/// lettre ; ce composant pose à la même place le modèle 3D de la lettre, et recommence quand le texte change.
/// </summary>
public class Texte3D : MonoBehaviour
{
    /// <summary>Modèle d'une lettre : 1 unité = taille de la police, origine sur la ligne d'écriture.</summary>
    public class Lettre
    {
        public readonly Vector3[] sommets, normales;
        public readonly int[] triangles;

        public Lettre(Mesh m)
        {
            sommets = m.vertices;
            normales = m.normals;
            triangles = m.triangles;
        }
    }

    const float Bord = 0.035f;              // liseré sombre des textes clairs (1 = taille de la police)

    static readonly List<Vector3> sommets = new List<Vector3>(), normales = new List<Vector3>();
    static readonly List<Vector2> uvs = new List<Vector2>();
    static readonly List<Color32> couleurs = new List<Color32>();
    static readonly List<int> triangles = new List<int>();

    TMP_Text texte;
    Dictionary<char, Lettre> alphabet;
    Mesh maillage;
    bool perime = true;

    public void Preparer(TMP_Text t, Dictionary<char, Lettre> lettres, Material matiere)
    {
        texte = t;
        alphabet = lettres;
        maillage = new Mesh { name = "Texte_3D" };
        maillage.MarkDynamic();
        var go = new GameObject("Lettres_3D") { layer = gameObject.layer };
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = maillage;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = matiere;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void OnEnable()
    {
        TMPro_EventManager.TEXT_CHANGED_EVENT.Add(TexteChange);
        perime = true;
    }

    void OnDisable() => TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(TexteChange);

    void OnDestroy() => Destroy(maillage);

    void TexteChange(Object t)
    {
        if (t == texte) perime = true;
    }

    void LateUpdate()
    {
        if (!perime) return;
        perime = false;

        // Texte plat invisible
        if (texte is TextMeshProUGUI) texte.canvasRenderer.SetAlpha(0f);
        else if (TryGetComponent(out MeshRenderer plat)) plat.enabled = false;

        sommets.Clear(); normales.Clear(); uvs.Clear(); couleurs.Clear(); triangles.Clear();
        var info = texte.textInfo;
        Vector3 milieu = texte.textBounds.center;
        for (int i = 0; i < info.characterCount; i++)
        {
            var c = info.characterInfo[i];
            if (!c.isVisible) continue;
            if (!alphabet.TryGetValue(c.character, out Lettre l))
            {
                Debug.LogWarning($"[Interface 3D] « {c.character} » n'a pas de modèle dans Lettres.obj : il ne s'affiche pas", this);
                continue;
            }
            float taille = c.scale * c.fontAsset.faceInfo.pointSize;
            var origine = new Vector3(c.origin, c.baseLine, 0f);
            Color32 teinte = ((Color)c.color).linear;
            float visible = c.color.a / 255f;                                   // un texte qui s'efface rétrécit
            float bord = ((Color)c.color).grayscale > 0.25f ? Bord : 0f;          // texte clair : le dos de la lettre dépasse autour
            var bois = new Vector2(i * 0.37f, i * 0.61f);                         // chaque lettre a son propre morceau de bois
            int debut = sommets.Count;
            for (int k = 0; k < l.sommets.Length; k++)
            {
                Vector3 p = l.sommets[k];
                if (p.z == 0f) p += l.normales[k] * bord;
                sommets.Add(milieu + (origine + p * taille - milieu) * visible);
                normales.Add(l.normales[k]);
                uvs.Add((Vector2)p + bois);
                couleurs.Add(teinte);
            }
            foreach (int t in l.triangles) triangles.Add(debut + t);
        }
        maillage.Clear();
        maillage.indexFormat = sommets.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        maillage.SetVertices(sommets);
        maillage.SetNormals(normales);
        maillage.SetUVs(0, uvs);
        maillage.SetColors(couleurs);
        maillage.SetTriangles(triangles, 0);
    }
}
