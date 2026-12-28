using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Morceau de fruit coupé, réutilisable. La coupe (EzySlice) calcule à chaque fois de nouveaux
/// maillages : ils dépendent de l'angle et de la position du coup, on ne peut donc pas les réutiliser.
/// Stratégie retenue, sans changer la mécanique de découpe :
/// - on réutilise le porte-morceau (GameObject, MeshFilter, MeshRenderer, Rigidbody, collider) au lieu
///   d'en créer deux à chaque coupe ;
/// - le maillage généré est détruit quand le morceau retourne dans la réserve (en Part 1, Destroy(objet)
///   laissait ces maillages en mémoire jusqu'au changement de scène).
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(Rigidbody))]
public class MorceauFruit : MonoBehaviour, IReinitialisable
{
    [Tooltip("Durée de vie d'un morceau (s), comme en Part 1.")]
    public float dureeVie = 8f;

    MeshFilter filtre;
    MeshRenderer rendu;
    Rigidbody corps;
    MeshCollider forme;
    FaceCoupe face;
    float minuteur;
    FeuCoupe feu;
    MaterialPropertyBlock bloc;
    static Mesh dome;
    static PhysicsMaterial matiere;
    static readonly int IdCouleur = Shader.PropertyToID("_BaseColor"), IdEmission = Shader.PropertyToID("_EmissionColor");

    /// <summary>De la face de coupe vers le reste du morceau (monde) : sens dans lequel la lame l'écarte.</summary>
    public Vector3 VersDedans => transform.TransformDirection(face.dedans);

    void Awake()
    {
        filtre = GetComponent<MeshFilter>();
        rendu = GetComponent<MeshRenderer>();
        corps = GetComponent<Rigidbody>();

        // Demi-fruit = dôme posé sur sa face plate : il bascule et se pose, au lieu de rouler comme une bille.
        // Le même petit dôme sert à tous les morceaux, seulement étiré à leurs dimensions.
        if (TryGetComponent(out SphereCollider sphere)) sphere.enabled = false;
        var go = new GameObject("Forme") { layer = gameObject.layer };
        go.transform.SetParent(transform, false);
        forme = go.AddComponent<MeshCollider>();
        forme.convex = true;
        forme.sharedMesh = Dome();
        if (matiere == null)
            matiere = new PhysicsMaterial("Morceau") { dynamicFriction = 0.8f, staticFriction = 0.9f, bounciness = 0.12f };
        forme.sharedMaterial = matiere;
        corps.angularDamping = 0.6f;
    }

    /// <summary>Donne au morceau son maillage (généré par la coupe), ses matériaux et sa vitesse.</summary>
    public void Habiller(Mesh maillage, Material[] materiaux, Vector3 echelle, Vector3 vitesse, Vector3 vitesseAngulaire)
    {
        filtre.sharedMesh = maillage;
        rendu.sharedMaterials = materiaux;
        transform.localScale = echelle;
        Transform t = forme.transform;
        if (FaceCoupe.Mesurer(maillage, out face))
        {
            t.SetLocalPositionAndRotation(face.centre, Quaternion.LookRotation(face.w, face.dedans));
            t.localScale = new Vector3(Mathf.Max(face.largeurU, 1e-4f), Mathf.Max(face.hauteur, 1e-4f), Mathf.Max(face.largeurW, 1e-4f));
        }
        else
        {
            var b = maillage.bounds;
            face.dedans = Vector3.up;
            t.SetLocalPositionAndRotation(b.center - Vector3.up * b.extents.y, Quaternion.identity);
            t.localScale = new Vector3(b.extents.x, b.size.y, b.extents.z);
        }
        corps.linearVelocity = vitesse;
        corps.angularVelocity = vitesseAngulaire;
    }

    // Demi-ellipsoïde de rayon 1 et de hauteur 1, face plate en bas
    static Mesh Dome()
    {
        if (dome != null) return dome;
        const int N = 10;
        var v = new List<Vector3>();
        foreach (var (y, r) in new[] { (0f, 1f), (0.6f, 0.8f), (0.9f, 0.436f) })
            for (int k = 0; k < N; k++)
            {
                float a = k * 2f * Mathf.PI / N;
                v.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
            }
        v.Add(Vector3.up);
        var tri = new List<int>();
        for (int e = 0; e < 2; e++)
            for (int k = 0; k < N; k++)
            {
                int a = e * N + k, b = e * N + (k + 1) % N;
                tri.AddRange(new[] { a, a + N, b, b, a + N, b + N });
            }
        for (int k = 0; k < N; k++) tri.AddRange(new[] { 2 * N + k, 3 * N, 2 * N + (k + 1) % N });
        for (int k = 1; k < N - 1; k++) tri.AddRange(new[] { 0, k, k + 1 });
        dome = new Mesh { name = "Dome" };
        dome.SetVertices(v);
        dome.SetTriangles(tri, 0);
        return dome;
    }

    /// <summary>
    /// Face de coupe : plus sombre que la peau pour une coupe lente, de plus en plus lumineuse avec la vitesse
    /// de la lame. Au-delà d'un seuil, elle prend feu.
    /// </summary>
    public void Trancher(Color interieur, float vitesse, float vitesseMin)
    {
        var maillage = filtre.sharedMesh;
        if (maillage == null || maillage.subMeshCount < 2) return;
        var r = ReglagesSabre.Actifs;
        float k = Mathf.InverseLerp(vitesseMin, r.vitesseEclatMax, vitesse);
        bloc ??= new MaterialPropertyBlock();
        Color c = interieur * Mathf.Lerp(r.eclatMin, 1f, k);
        c.a = 1f;
        bloc.SetColor(IdCouleur, c);
        bloc.SetColor(IdEmission, interieur * (r.eclatEmission * k));
        rendu.SetPropertyBlock(bloc, maillage.subMeshCount - 1);

        if (vitesse < r.vitesseFeu || r.materiauFeu == null) return;
        if (feu == null) feu = FeuCoupe.Creer(transform, r.materiauFeu);
        feu.Allumer(face, Mathf.InverseLerp(r.vitesseFeu * 0.5f, r.vitesseFeu * 1.6f, vitesse), r.dureeFeu);
    }

    public Rigidbody Corps => corps;

    public void OnPrendre() => minuteur = dureeVie;

    public void OnRendre()
    {
        if (feu != null) feu.Eteindre();
        // Le maillage généré par la coupe n'est plus utilisé : on le libère tout de suite
        var m = filtre.sharedMesh;
        filtre.sharedMesh = null;
        if (m != null) Destroy(m);
    }

    void Update()
    {
        minuteur -= Time.deltaTime;
        if (minuteur <= 0f) ReserveObjets.Rendre(gameObject);
    }
}
