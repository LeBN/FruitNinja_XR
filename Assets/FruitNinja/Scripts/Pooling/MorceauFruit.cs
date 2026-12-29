using System;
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
    Mesh enveloppe;
    static PhysicsMaterial matiere;
    static readonly List<Vector3> sommets = new List<Vector3>(), points = new List<Vector3>();
    static readonly List<int> triangles = new List<int>();
    static readonly Vector3[] directions = Directions(), plusAvance = new Vector3[26], plusLoin = new Vector3[26];
    static readonly float[] avance = new float[26], distance = new float[26];
    static readonly int IdCouleur = Shader.PropertyToID("_BaseColor"), IdEmission = Shader.PropertyToID("_EmissionColor");

    /// <summary>De la face de coupe vers le reste du morceau (monde) : sens dans lequel la lame l'écarte.</summary>
    public Vector3 VersDedans => transform.TransformDirection(face.dedans);

    void Awake()
    {
        filtre = GetComponent<MeshFilter>();
        rendu = GetComponent<MeshRenderer>();
        corps = GetComponent<Rigidbody>();

        // Collision à la forme du morceau : il bascule et se pose sur sa face plate, au lieu de rouler comme une bille
        if (TryGetComponent(out SphereCollider sphere)) sphere.enabled = false;
        var go = new GameObject("Forme") { layer = gameObject.layer };
        go.transform.SetParent(transform, false);
        forme = go.AddComponent<MeshCollider>();
        forme.convex = true;
        enveloppe = new Mesh { name = "Enveloppe" };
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
        if (!FaceCoupe.Mesurer(maillage, out face)) face.dedans = Vector3.up;
        Envelopper(maillage);
        corps.linearVelocity = vitesse;
        corps.angularVelocity = vitesseAngulaire;
    }

    // Enveloppe simplifiée du morceau, à partir de 26 directions autour de lui. On garde pour chacune le sommet le plus
    // avancé, et le plus éloigné du centre parmi ceux qui pointent par là (queue, pointe de banane). Elle est ramenée à une
    // taille de 1, l'échelle étant portée par l'objet « Forme », pour que le calcul physique reste précis.
    void Envelopper(Mesh maillage)
    {
        var b = maillage.bounds;
        float taille = Mathf.Max(b.extents.x, b.extents.y, b.extents.z, 1e-4f);
        maillage.GetVertices(sommets);
        Array.Clear(avance, 0, avance.Length);
        Array.Clear(distance, 0, distance.Length);
        foreach (var s in sommets)
        {
            Vector3 v = (s - b.center) / taille;
            int vers = 0;
            float mieux = 0f;
            for (int d = 0; d < directions.Length; d++)
            {
                float a = Vector3.Dot(v, directions[d]);
                if (a > avance[d]) { avance[d] = a; plusAvance[d] = v; }
                if (a > mieux) { mieux = a; vers = d; }
            }
            if (v.sqrMagnitude > distance[vers]) { distance[vers] = v.sqrMagnitude; plusLoin[vers] = v; }
        }
        points.Clear();
        for (int d = 0; d < directions.Length; d++)
        {
            if (avance[d] > 0f && !points.Contains(plusAvance[d])) points.Add(plusAvance[d]);
            if (distance[d] > 0f && !points.Contains(plusLoin[d])) points.Add(plusLoin[d]);
        }
        // Tranche très fine : on lui garde un peu d'épaisseur, une enveloppe plate n'est pas calculable
        points.Add((face.centre - b.center) / taille + face.dedans * 0.05f);
        triangles.Clear();
        for (int i = 2; i < points.Count; i++) { triangles.Add(0); triangles.Add(i - 1); triangles.Add(i); }
        enveloppe.Clear();
        enveloppe.SetVertices(points);
        enveloppe.SetTriangles(triangles, 0);
        forme.transform.localPosition = b.center;
        forme.transform.localScale = Vector3.one * taille;
        forme.sharedMesh = enveloppe;
    }

    static Vector3[] Directions()
    {
        var l = new List<Vector3>();
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                    if (x != 0 || y != 0 || z != 0) l.Add(new Vector3(x, y, z).normalized);
        return l.ToArray();
    }

    void OnDestroy() => Destroy(enveloppe);

    /// <summary>
    /// Face de coupe : plus sombre que la peau pour une coupe lente, de plus en plus lumineuse avec la vitesse
    /// de la lame. Au-delà d'un seuil, elle prend feu.
    /// </summary>
    public void Trancher(Color interieur, float vitesse, float vitesseMin)
    {
        var maillage = filtre.sharedMesh;
        if (maillage == null || maillage.subMeshCount < 2) return;
        var r = ReglagesSabre.Actifs;
        float eclat = Mathf.Lerp(r.eclatMin, 1f, Mathf.InverseLerp(vitesseMin, r.vitesseEclatMax, vitesse));
        bloc ??= new MaterialPropertyBlock();
        Color c = interieur * eclat;
        c.a = 1f;
        bloc.SetColor(IdCouleur, c);
        bloc.SetColor(IdEmission, interieur * (r.eclatEmission * eclat));   // jamais 0 : une face dos à la lune serait noire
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
