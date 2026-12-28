using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Flammes rouges le long du bord coupé d'un morceau. Le contour de la face de coupe sert de base à une
/// bande de flammes, animée par le shader FruitNinja/FeuCoupe (elles montent vers le haut du monde).
/// Un seul maillage par porte-morceau, réécrit à chaque coupe : rien n'est créé en cours de partie.
/// </summary>
public class FeuCoupe : MonoBehaviour
{
    static readonly int IdForce = Shader.PropertyToID("_Force"), IdGraine = Shader.PropertyToID("_Graine");
    static readonly List<Vector3> sommets = new List<Vector3>(), contour = new List<Vector3>(), points = new List<Vector3>(), normales = new List<Vector3>();
    static readonly List<Vector2> uvs = new List<Vector2>();
    static readonly List<int> indices = new List<int>();

    Mesh maillage;
    MeshRenderer rendu;
    MaterialPropertyBlock bloc;
    float force, duree, age, graine;

    public static FeuCoupe Creer(Transform morceau, Material mat)
    {
        var go = new GameObject("Feu");
        go.transform.SetParent(morceau, false);
        var f = go.AddComponent<FeuCoupe>();
        f.maillage = new Mesh { name = "Feu" };
        f.maillage.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = f.maillage;
        f.rendu = go.AddComponent<MeshRenderer>();
        f.rendu.sharedMaterial = mat;
        f.rendu.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        f.rendu.receiveShadows = false;
        f.bloc = new MaterialPropertyBlock();
        go.SetActive(false);
        return f;
    }

    public void Allumer(Mesh morceau, float force, float duree)
    {
        if (!Contour(morceau)) return;
        this.force = force;
        this.duree = duree;
        age = 0f;
        graine = Random.value * 50f;

        points.Clear();
        normales.Clear();
        uvs.Clear();
        indices.Clear();
        Vector3 centre = Vector3.zero;
        foreach (var p in contour) centre += p / contour.Count;
        float tour = 0f, echelle = transform.lossyScale.x;
        int n = contour.Count;
        const int Coupes = 3;                                  // chaque arête est recoupée : flammes plus fines que le contour
        for (int i = 0; i <= n * Coupes; i++)
        {
            int e = i / Coupes % n;
            Vector3 a = contour[e], b = contour[(e + 1) % n];
            Vector3 p = Vector3.Lerp(a, b, i % Coupes / (float)Coupes);
            Vector3 dehors = (p - centre).normalized;
            // 3 rangées : braise sur la face (0), bord (0,35), pointe des flammes (1)
            Ajouter(Vector3.Lerp(p, centre, 0.22f), dehors, tour, 0f);
            Ajouter(p, dehors, tour, 0.35f);
            Ajouter(p, dehors, tour, 1f);
            tour += (b - a).magnitude / Coupes * echelle;
        }
        for (int i = 0; i < n * Coupes; i++)
            for (int j = 0; j < 2; j++)
            {
                int k = i * 3 + j;
                indices.Add(k); indices.Add(k + 1); indices.Add(k + 3);
                indices.Add(k + 1); indices.Add(k + 4); indices.Add(k + 3);
            }
        maillage.Clear();
        maillage.SetVertices(points);
        maillage.SetNormals(normales);
        maillage.SetUVs(0, uvs);
        maillage.SetTriangles(indices, 0);
        var bornes = maillage.bounds;
        bornes.Expand(0.4f / Mathf.Max(0.01f, echelle));       // les flammes dépassent (déplacées par le shader)
        maillage.bounds = bornes;
        gameObject.SetActive(true);
        Appliquer();
    }

    static void Ajouter(Vector3 p, Vector3 n, float u, float v)
    {
        points.Add(p);
        normales.Add(n);
        uvs.Add(new Vector2(u, v));
    }

    // EzySlice remplit la face de coupe en éventail : (p0, pi, pi+1). On en ressort le contour, dans l'ordre.
    static bool Contour(Mesh m)
    {
        contour.Clear();
        indices.Clear();
        m.GetVertices(sommets);
        m.GetTriangles(indices, m.subMeshCount - 1);
        if (indices.Count < 3) return false;
        bool Pareil(int i, int j) => (sommets[indices[i]] - sommets[indices[j]]).sqrMagnitude < 1e-12f;
        // Selon la moitié, les triangles tournent dans un sens ou dans l'autre
        bool inverse = indices.Count >= 6 && Pareil(1, 5);
        contour.Add(sommets[indices[0]]);
        contour.Add(sommets[indices[inverse ? 2 : 1]]);
        for (int i = 0; i + 2 < indices.Count; i += 3) contour.Add(sommets[indices[i + (inverse ? 1 : 2)]]);
        return contour.Count >= 3;
    }

    public void Eteindre() => gameObject.SetActive(false);

    void Update()
    {
        age += Time.deltaTime;
        if (age >= duree) { gameObject.SetActive(false); return; }
        Appliquer();
    }

    void Appliquer()
    {
        float t = age / duree;
        bloc.SetFloat(IdForce, force * Mathf.Clamp01(age / 0.06f + 0.4f) * (1f - t * t));
        bloc.SetFloat(IdGraine, graine);
        rendu.SetPropertyBlock(bloc);
    }

    void OnDestroy()
    {
        if (maillage != null) Destroy(maillage);
    }
}
