using UnityEngine;
using EzySlice;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Découpe avec le sabre : un segment (startSlicePoint -> endSlicePoint) détecte les objets
/// "Sliceable". Fruit -> coupé en deux + jus au point de contact ; bombe -> explosion + pénalité ;
/// fruit de départ -> lance la partie ; fruit de difficulté -> sélection ; fruit Retour -> menu principal.
/// Les sons sont joués en 3D au point de contact (SonSpatial).
/// Part 2 : les fruits, la bombe, les morceaux et les effets viennent de la réserve (ReserveObjets) et y
/// retournent ; un objet n'est résolu qu'une fois (ObjetLance.Resoudre), même touché par les deux sabres.
/// </summary>
public class SwordSlicer : MonoBehaviour
{
    public Transform startSlicePoint;
    public Transform endSlicePoint;
    public LayerMask sliceableLayer;
    public Material crossSectionMaterial;
    public float cutForce = 2000f;
    [Tooltip("Vitesse minimale de la lame au point de contact (m/s) : en dessous, rien n'est coupé.")]
    public float vitesseMinCoupe = 1.5f;

    [Header("Effets (variante PCVR / variante Quest)")]
    [Tooltip("Explosion de bombe - version PCVR.")]
    public GameObject explosionVFX;
    [Tooltip("Explosion de bombe - version Quest (allégée).")]
    public GameObject explosionVFXQuest;
    [Tooltip("Jus de fruit à la coupe - version PCVR.")]
    public GameObject fruitJuiceFXPrefab;
    [Tooltip("Jus de fruit à la coupe - version Quest (allégée).")]
    public GameObject fruitJuiceFXPrefabQuest;
    public float fxLifetime = 3f;

    [Header("Morceaux (réutilisés)")]
    [Tooltip("Porte-morceau réutilisable : reçoit le maillage calculé par la coupe.")]
    public GameObject morceauPrefab;

    [Header("Sons")]
    public AudioClip fruitCutSound;
    public AudioClip bombExplosionSound;
    [Range(0f, 1f)] public float fruitCutVolume = 0.45f;

    [Header("Pénalité bombe")]
    public int bombPenalty = 3;
    [Range(0f, 1f)] public float bombHapticAmplitude = 0.9f;
    public float bombHapticDuration = 0.35f;

    public string bombTag = "Bomb";
    public string startButtonTag = "StartButton";
    public GameObject gameManager;

    // Anti-répétition pendant le passage de la lame : date de la dernière coupe de chaque objet.
    // (Part 1 : une coroutine et un WaitForSeconds alloués à chaque coupe.)
    private readonly Dictionary<int, float> derniereCoupe = new Dictionary<int, float>(64);
    private float sliceCooldown = 0.15f; // 150 ms d'intervalle de securite

    // Geste : position précédente de la lame, pour connaître sa direction de déplacement
    private Vector3 debutPrecedent, finPrecedente;
    private bool gesteConnu;
    private Vector3 vitesseDebut, vitesseFin;

    private GameObject ExplosionFx => PlatformFx.Pick(explosionVFX, explosionVFXQuest);
    private GameObject JuiceFx => PlatformFx.Pick(fruitJuiceFXPrefab, fruitJuiceFXPrefabQuest);

    private void Start()
    {
        if (gameManager == null)
        {
            GameManager gmSearch = FindFirstObjectByType<GameManager>();
            if (gmSearch != null)
                gameManager = gmSearch.gameObject;
        }

        // Effets : fournis par le chargeur de la scène ; à défaut, variantes référencées ici (PlatformFx)
        if (!EffetsJeu.Disponible(EffetsJeu.Type.Jus) && JuiceFx != null) EffetsJeu.Enregistrer(EffetsJeu.Type.Jus, JuiceFx);
        if (!EffetsJeu.Disponible(EffetsJeu.Type.Explosion) && ExplosionFx != null) EffetsJeu.Enregistrer(EffetsJeu.Type.Explosion, ExplosionFx);
        if (morceauPrefab != null) ReserveObjets.Prechauffer(morceauPrefab, 12);
    }

    void FixedUpdate()
    {
        if (Physics.Linecast(startSlicePoint.position, endSlicePoint.position, out RaycastHit hit, sliceableLayer))
        {
            // Lame trop lente : elle touche sans couper (et pourra couper le même objet si elle accélère)
            if (VitesseAuContact(hit.point).magnitude < vitesseMinCoupe) return;

            GameObject target = hit.collider.gameObject;
            int id = target.GetInstanceID();
            if (!derniereCoupe.TryGetValue(id, out float t) || Time.time - t > sliceCooldown)
            {
                derniereCoupe[id] = Time.time;
                SliceObject(target, hit.point);
            }
        }
    }

    // Vitesse de la lame, mesurée à chaque image : c'est le rythme auquel la pose de la manette change
    void Update()
    {
        Vector3 debut = startSlicePoint.position, fin = endSlicePoint.position;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        vitesseDebut = gesteConnu ? (debut - debutPrecedent) / dt : Vector3.zero;
        vitesseFin = gesteConnu ? (fin - finPrecedente) / dt : Vector3.zero;
        debutPrecedent = debut;
        finPrecedente = fin;
        gesteConnu = true;
    }

    void OnDisable()
    {
        gesteConnu = false;
        vitesseDebut = vitesseFin = Vector3.zero;
    }

    // Vitesse de la lame à l'endroit du contact (le bout va plus vite que la garde)
    private Vector3 VitesseAuContact(Vector3 contact)
    {
        Vector3 debut = startSlicePoint.position, axe = endSlicePoint.position - debut;
        float t = Mathf.Clamp01(Vector3.Dot(contact - debut, axe) / Mathf.Max(axe.sqrMagnitude, 1e-6f));
        return Vector3.Lerp(vitesseDebut, vitesseFin, t);
    }

    /// <summary>
    /// Normale du plan de coupe. Le plan passe par le point de contact et contient deux directions :
    /// l'axe de la lame et son déplacement à cet endroit. Leur produit vectoriel est perpendiculaire aux deux.
    /// </summary>
    public static Vector3 NormaleDeCoupe(Vector3 axeLame, Vector3 deplacement)
    {
        Vector3 n = Vector3.Cross(axeLame.normalized, deplacement.normalized);
        // Geste dans l'axe de la lame (estoc) ou nul : une infinité de plans conviennent, on coupe à l'horizontale
        return n.sqrMagnitude > 0.01f ? n.normalized : Vector3.up;
    }

    public void SliceObject(GameObject target) => SliceObject(target, target != null ? target.transform.position : Vector3.zero);

    public void SliceObject(GameObject target, Vector3 contactPoint)
    {
        if (target == null || !target.activeInHierarchy) return;

        // Objet lancé déjà résolu (coupé ou explosé, éventuellement par l'autre sabre) : rien à recompter
        target.TryGetComponent(out ObjetLance lance);
        if (lance != null && lance.Resolu) return;

        GameManager gm = gameManager != null ? gameManager.GetComponent<GameManager>() : null;

        // Fruit de démarrage
        if (target.CompareTag(startButtonTag))
        {
            if (gm != null)
                gm.StartGame();

            EffetsJeu.Jouer(EffetsJeu.Type.Jus, contactPoint, FruitColor(target));
            PlaySound(fruitCutSound, contactPoint, fruitCutVolume);
            Destroy(target);   // fruit START : un seul par partie, il n'est pas mis en réserve
            return;
        }

        // Bombe : explosion au point de contact + pénalité (score, texte, vibration)
        if (target.CompareTag(bombTag))
        {
            if (lance != null) lance.Resoudre(ObjetLance.Etat.Explose);
            PlaySound(bombExplosionSound, contactPoint);
            EffetsJeu.Jouer(EffetsJeu.Type.Explosion, contactPoint);
            PenaltyPopup.Spawn(contactPoint + Vector3.up * 0.15f, "-" + bombPenalty, new Color(1f, 0.2f, 0.15f));
            Vibrations.Envoyer(bombHapticAmplitude, bombHapticDuration);

            if (gm != null)
            {
                gm.AddScore(-bombPenalty);
                gm.ResetFruitsOnBomb();
            }

            ReserveObjets.Rendre(target);
            return;
        }

        // Fruit de sélection de difficulté : coupé comme un fruit (sans score), puis sélection
        DifficultyFruit difficultyFruit = target.GetComponentInParent<DifficultyFruit>();
        if (difficultyFruit != null)
        {
            SliceIntoPieces(target, contactPoint);
            difficultyFruit.OnSliced();
            return;
        }

        // Fruit Retour : coupé (sans score), puis retour au menu principal
        FruitRetour retour = target.GetComponentInParent<FruitRetour>();
        if (retour != null)
        {
            SliceIntoPieces(target, contactPoint);
            retour.OnSliced();
            return;
        }

        // Fruit normal (ou pomme d'or) : coupé, compté une seule fois, rendu à la réserve
        if (!SliceIntoPieces(target, contactPoint)) return;
        if (lance != null) lance.Resoudre(ObjetLance.Etat.Coupe);

        if (gm != null)
            gm.AddScore(lance != null ? lance.valeur : 1);

        ReserveObjets.Rendre(target);
    }

    // Coupe l'objet en deux moitiés physiques, joue le son et l'effet de jus au point de contact.
    // Ne détruit pas l'objet d'origine.
    private bool SliceIntoPieces(GameObject target, Vector3 contactPoint)
    {
        Vector3 normale = NormaleDeCoupe(endSlicePoint.position - startSlicePoint.position, VitesseAuContact(contactPoint));
        SlicedHull hull = target.Slice(contactPoint, normale, crossSectionMaterial);
        // Collider plus large que le maillage : le plan peut passer à côté. Même angle, mais par le centre du fruit.
        if (hull == null && target.TryGetComponent(out Renderer r)) hull = target.Slice(r.bounds.center, normale, crossSectionMaterial);
        if (hull == null) return false;

        Rigidbody originalRb = target.GetComponent<Rigidbody>();
        Vector3 originalVelocity = originalRb ? originalRb.linearVelocity : Vector3.zero;
        Vector3 originalAngularVelocity = originalRb ? originalRb.angularVelocity : Vector3.zero;

        if (morceauPrefab != null)
        {
            // Part 2 : les maillages calculés par EzySlice sont posés sur des porte-morceaux réutilisés
            // (position et échelle MONDE du fruit, même pour un fruit rangé dans un parent)
            int sous = hull.upperHull != null ? hull.upperHull.subMeshCount : hull.lowerHull != null ? hull.lowerHull.subMeshCount : 1;
            Material[] mats = target.TryGetComponent(out ObjetLance l) ? l.MateriauxCoupe(crossSectionMaterial, sous) : MateriauxCoupe(target, sous);
            PoserMorceau(hull.upperHull, mats, target.transform, originalVelocity, originalAngularVelocity);
            PoserMorceau(hull.lowerHull, mats, target.transform, originalVelocity, originalAngularVelocity);
        }
        else
        {
            GameObject upperHull = hull.CreateUpperHull(target, crossSectionMaterial);
            GameObject lowerHull = hull.CreateLowerHull(target, crossSectionMaterial);
            PlaceLikeOriginal(upperHull, target.transform);
            PlaceLikeOriginal(lowerHull, target.transform);
            AddPhysicsToSlice(upperHull, originalVelocity, originalAngularVelocity);
            AddPhysicsToSlice(lowerHull, originalVelocity, originalAngularVelocity);
        }

        PlaySound(fruitCutSound, contactPoint, fruitCutVolume);
        EffetsJeu.Jouer(EffetsJeu.Type.Jus, contactPoint, FruitColor(target));
        return true;
    }

    private void PoserMorceau(Mesh maillage, Material[] mats, Transform original, Vector3 vitesse, Vector3 vitesseAngulaire)
    {
        if (maillage == null) return;
        var go = ReserveObjets.Prendre(morceauPrefab, original.position, original.rotation);
        var m = go.GetComponent<MorceauFruit>();
        m.Habiller(maillage, mats, original.lossyScale, vitesse, vitesseAngulaire);
        m.Corps.AddExplosionForce(cutForce, go.transform.position, 5f);
        m.Corps.AddTorque(Random.insideUnitSphere * 3f, ForceMode.Impulse);
    }

    private Material[] MateriauxCoupe(GameObject original, int sousMaillages)
    {
        var shared = original.GetComponent<MeshRenderer>().sharedMaterials;
        if (sousMaillages <= shared.Length) return shared;
        var mats = new Material[shared.Length + 1];
        System.Array.Copy(shared, mats, shared.Length);
        mats[shared.Length] = crossSectionMaterial;
        return mats;
    }

    private static void PlaceLikeOriginal(GameObject piece, Transform original)
    {
        if (piece == null) return;
        piece.transform.SetParent(null);
        piece.transform.SetPositionAndRotation(original.position, original.rotation);
        piece.transform.localScale = original.lossyScale;
    }

    public static Color? FruitColor(GameObject target)
    {
        var rend = target.GetComponent<Renderer>();
        if (rend == null || rend.sharedMaterial == null) return null;
        var mat = rend.sharedMaterial;
        if (mat.HasProperty("_Teinte")) return mat.GetColor("_Teinte");   // pomme d'or (shader OrReflet)
        if (target.TryGetComponent(out MeshFilter mf) && CouleursJus.Trouver(mf.sharedMesh, out Color jus)) return jus;
        if (mat.HasProperty("_BaseColor")) return mat.GetColor("_BaseColor");
        if (mat.HasProperty("_Color")) return mat.color;
        return null;
    }

    private void AddPhysicsToSlice(GameObject slicedObject, Vector3 inheritedVelocity, Vector3 inheritedAngularVelocity)
    {
        if (slicedObject == null) return;

        Rigidbody rb = slicedObject.AddComponent<Rigidbody>();
        slicedObject.AddComponent<SphereCollider>();

        rb.linearVelocity = inheritedVelocity;
        rb.angularVelocity = inheritedAngularVelocity;
        rb.AddExplosionForce(cutForce, slicedObject.transform.position, 5f);
        rb.AddTorque(Random.insideUnitSphere * 3f, ForceMode.Impulse);
        Destroy(slicedObject, 8f);
    }

    private static void PlaySound(AudioClip clip, Vector3 position, float volume = 1f)
    {
        SonSpatial.Jouer(clip, position, volume);
    }
}
