using UnityEngine;

/// <summary>
/// Traînée rouge derrière la lame. Elle relie les positions de la lame des derniers centièmes de seconde :
/// vive près de la pointe et de la lame, transparente vers la garde et vers l'arrière.
/// Longueur et intensité suivent la vitesse ; rien pour un geste lent, ni pour le plat ou le dos.
/// </summary>
[DefaultExecutionOrder(50)]
public class TraineeLame : MonoBehaviour
{
    const int MaxPoses = 40, Lisse = 32, Colonnes = 5;
    struct Pose { public Vector3 debut, fin; public float date, force; }

    readonly Pose[] poses = new Pose[MaxPoses];
    int nombre;
    GesteLame geste;
    Mesh maillage;
    GameObject objet;
    MeshRenderer rendu;
    readonly Vector3[] sommets = new Vector3[(Lisse + 1) * Colonnes];
    readonly Color[] couleurs = new Color[(Lisse + 1) * Colonnes];
    readonly Vector2[] uvs = new Vector2[(Lisse + 1) * Colonnes];
    float force;

    /// <summary>Intensité actuelle (0 à 1).</summary>
    public float Force => force;

    void Start()
    {
        geste = GetComponent<GesteLame>();
        var r = ReglagesSabre.Actifs;
        if (r.materiauTrainee == null || geste == null) { enabled = false; return; }
        objet = new GameObject("Trainee_" + name);
        maillage = new Mesh { name = "Trainee" };
        maillage.MarkDynamic();
        objet.AddComponent<MeshFilter>().sharedMesh = maillage;
        rendu = objet.AddComponent<MeshRenderer>();
        rendu.sharedMaterial = r.materiauTrainee;
        rendu.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rendu.receiveShadows = false;
        rendu.enabled = false;

        var tri = new int[Lisse * (Colonnes - 1) * 6];
        int t = 0;
        for (int i = 0; i < Lisse; i++)
            for (int c = 0; c < Colonnes - 1; c++)
            {
                int a = i * Colonnes + c, b = a + Colonnes;
                tri[t++] = a; tri[t++] = b; tri[t++] = a + 1;
                tri[t++] = a + 1; tri[t++] = b; tri[t++] = b + 1;
            }
        maillage.vertices = sommets;
        maillage.triangles = tri;
    }

    void OnDisable()
    {
        nombre = 0;
        force = 0f;
        if (rendu != null) rendu.enabled = false;
    }

    void OnDestroy()
    {
        if (maillage != null) Destroy(maillage);
        if (objet != null) Destroy(objet);
    }

    void LateUpdate()
    {
        var r = ReglagesSabre.Actifs;
        if (!geste.Valide) { nombre = 0; force = 0f; rendu.enabled = false; return; }

        float voulu = Mathf.InverseLerp(r.vitesseTrainee.x, r.vitesseTrainee.y, geste.VitesseFin.magnitude) * Mathf.InverseLerp(0.35f, 0.8f, geste.Alignement);
        force = Mathf.Lerp(force, voulu, 1f - Mathf.Exp(-Time.deltaTime / 0.025f));

        // Pose la plus récente en tête
        System.Array.Copy(poses, 0, poses, 1, MaxPoses - 1);
        poses[0] = new Pose { debut = geste.Debut.position, fin = geste.Fin.position, date = Time.time, force = force };
        nombre = Mathf.Min(nombre + 1, MaxPoses);
        int utiles = 1;
        float forceMax = force;
        while (utiles < nombre && Time.time - poses[utiles].date <= r.dureeTrainee) { forceMax = Mathf.Max(forceMax, poses[utiles].force); utiles++; }
        if (utiles < nombre) utiles++;                                  // une pose de plus, pour finir exactement à dureeTrainee
        if (utiles < 2 || forceMax < 0.01f) { rendu.enabled = false; return; }

        float duree = Mathf.Min(r.dureeTrainee, Time.time - poses[utiles - 1].date);
        int s = 0;
        for (int i = 0; i <= Lisse; i++)
        {
            float a = i / (float)Lisse;                                    // 0 = lame, 1 = bout de la traînée
            float date = Time.time - a * duree;
            while (s < utiles - 2 && poses[s + 1].date > date) s++;
            float k = Mathf.InverseLerp(poses[s].date, poses[s + 1].date, date);
            Vector3 d = Courbe(s, k, utiles, false), f = Courbe(s, k, utiles, true);
            float fo = Mathf.Lerp(poses[s].force, poses[s + 1].force, k);
            float interieur = Mathf.Lerp(0.3f, 0.97f, a * a);            // croissant : s'affine vers l'arrière
            for (int c = 0; c < Colonnes; c++)
            {
                float u = c / (float)(Colonnes - 1);
                int v = i * Colonnes + c;
                sommets[v] = Vector3.LerpUnclamped(d, f, Mathf.Lerp(interieur, 1.01f, u));
                uvs[v] = new Vector2(a, u);
                couleurs[v] = new Color(1f, 1f, 1f, fo);
            }
        }
        maillage.vertices = sommets;
        maillage.uv = uvs;
        maillage.colors = couleurs;
        maillage.RecalculateBounds();
        rendu.enabled = true;
    }

    // Courbe de Catmull-Rom entre les poses : un arc lisse même à 72 images/s
    Vector3 Courbe(int i, float k, int n, bool fin)
    {
        Vector3 P(int j) { j = Mathf.Clamp(j, 0, n - 1); return fin ? poses[j].fin : poses[j].debut; }
        Vector3 a = P(i - 1), b = P(i), c = P(i + 1), d = P(i + 2);
        return 0.5f * (2f * b + (c - a) * k + (2f * a - 5f * b + 4f * c - d) * k * k + (3f * b - a - 3f * c + d) * k * k * k);
    }
}
