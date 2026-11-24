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
    SphereCollider sphere;
    float minuteur;

    void Awake()
    {
        filtre = GetComponent<MeshFilter>();
        rendu = GetComponent<MeshRenderer>();
        corps = GetComponent<Rigidbody>();
        sphere = GetComponent<SphereCollider>();
    }

    /// <summary>Donne au morceau son maillage (généré par la coupe), ses matériaux et sa vitesse.</summary>
    public void Habiller(Mesh maillage, Material[] materiaux, Vector3 echelle, Vector3 vitesse, Vector3 vitesseAngulaire)
    {
        filtre.sharedMesh = maillage;
        rendu.sharedMaterials = materiaux;
        transform.localScale = echelle;
        if (sphere != null)
        {
            // Même ajustement automatique que AddComponent<SphereCollider>() en Part 1
            var b = maillage.bounds;
            sphere.center = b.center;
            sphere.radius = Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z));
        }
        corps.linearVelocity = vitesse;
        corps.angularVelocity = vitesseAngulaire;
    }

    public Rigidbody Corps => corps;

    public void OnPrendre() => minuteur = dureeVie;

    public void OnRendre()
    {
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
