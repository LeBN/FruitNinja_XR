using UnityEngine;
using EzySlice;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

/// <summary>
/// Sabre : détecte les objets touchés par la lame et décide de la suite avec PhysiqueCoupe.
/// - tranchant assez rapide : fruit coupé en deux + jus, bombe qui explose + pénalité ;
/// - coup trop faible : le fruit entamé reste pris sur la lame (FruitsSurLame), sans compter ;
/// - plat, dos ou contact lent : l'objet rebondit, avec un son selon sa matière.
/// Fruits des menus : départ de la partie, difficulté, retour au menu principal.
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

    // Objets que ce sabre ne touche plus pendant un court instant -> date de fin
    private readonly Dictionary<long, float> ignoreJusqua = new Dictionary<long, float>(256);
    private float sliceCooldown = 0.15f; // 150 ms d'intervalle de securite

    private GesteLame geste;
    private FruitsSurLame prises;
    private HapticImpulsePlayer manette;
    private float vitesseCoup;      // vitesse de la lame pour la coupe en cours (éclat et feu des morceaux)
    private Vector3 directionCoup;  // sens du coup : les morceaux sont un peu entraînés par la lame

    private void Awake()
    {
        geste = GesteLame.Pour(this);
        if (!TryGetComponent(out prises)) prises = gameObject.AddComponent<FruitsSurLame>();
        if (!TryGetComponent(out TraineeLame _)) gameObject.AddComponent<TraineeLame>();
        manette = GetComponentInParent<HapticImpulsePlayer>(true);
        // Les chocs lame / fruit sont calculés ici : sans cela, le moteur physique les pousserait une seconde fois
        foreach (var c in GetComponentsInChildren<Collider>(true)) c.excludeLayers |= sliceableLayer;
    }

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

    static readonly RaycastHit[] touches = new RaycastHit[16];
    static readonly Collider[] surLaGarde = new Collider[8];
    static readonly HashSet<int> vusCetteImage = new HashSet<int>();

    /// <summary>
    /// Une fois par image, après la mesure du geste. La lame est testée à plusieurs positions entre l'image
    /// précédente et maintenant : un coup rapide ne passe pas à travers un fruit sans le toucher.
    /// </summary>
    void Update()
    {
        if (!geste.Valide) return;
        int pas = Mathf.Clamp(Mathf.CeilToInt(geste.Deplacement / 0.06f), 1, 8);
        vusCetteImage.Clear();
        for (int i = 1; i <= pas; i++)
        {
            geste.Pose(i / (float)pas, out Vector3 debut, out Vector3 fin);
            Vector3 axe = fin - debut;
            int n = Physics.RaycastNonAlloc(debut, axe.normalized, touches, axe.magnitude, sliceableLayer);
            for (int k = 0; k < n; k++) Essayer(touches[k].collider, touches[k].point, debut, fin);
            // Un rayon ne voit pas une sphère dont il part de l'intérieur : près de la main, la garde est déjà dans la zone du fruit
            n = Physics.OverlapSphereNonAlloc(debut, 0.001f, surLaGarde, sliceableLayer);
            for (int k = 0; k < n; k++) Essayer(surLaGarde[k], debut, debut, fin);
        }
    }

    void Essayer(Collider zone, Vector3 contact, Vector3 debut, Vector3 fin)
    {
        GameObject cible = zone.gameObject;
        if (!cible.activeInHierarchy || vusCetteImage.Contains(cible.GetInstanceID())) return;
        if (Toucher(cible, zone, contact, debut, fin)) vusCetteImage.Add(cible.GetInstanceID());
    }

    // La zone de contact est plus large que le fruit, pour couper facilement. Un rebond ou une lame prise doivent
    // au contraire se voir : ils attendent que la lame atteigne le modèle (assimilé à un ellipsoïde).
    static bool ToucheModele(GameObject cible, Vector3 debut, Vector3 fin)
    {
        if (!cible.TryGetComponent(out Renderer rendu)) return true;
        Bounds b = rendu.localBounds;
        Vector3 Reduit(Vector3 p)
        {
            Vector3 q = cible.transform.InverseTransformPoint(p) - b.center;
            return new Vector3(q.x / Mathf.Max(b.extents.x, 1e-5f), q.y / Mathf.Max(b.extents.y, 1e-5f), q.z / Mathf.Max(b.extents.z, 1e-5f));
        }
        Vector3 a = Reduit(debut), d = Reduit(fin) - a;
        float t = Mathf.Clamp01(-Vector3.Dot(a, d) / Mathf.Max(d.sqrMagnitude, 1e-9f));
        return (a + d * t).sqrMagnitude <= 1f;
    }

    // Décide de ce que devient l'objet touché : coupé, pris sur la lame ou renvoyé. Faux : pas encore vraiment touché
    bool Toucher(GameObject cible, Collider collider, Vector3 contact, Vector3 debutLame, Vector3 finLame)
    {
        if (ignoreJusqua.TryGetValue(Cle(cible), out float fin) && Time.time < fin) return true;

        cible.TryGetComponent(out ObjetLance lance);
        if (lance != null && (lance.Resolu || (lance.Coince && prises.Contient(lance)))) return true;

        var r = ReglagesSabre.Actifs;
        var matiere = r.Trouver(cible);
        cible.TryGetComponent(out Rigidbody rb);
        Vector3 vObjet = rb != null && !rb.isKinematic ? rb.linearVelocity : Vector3.zero;
        Vector3 vLame = VitesseAuContact(contact);
        var res = PhysiqueCoupe.Decider(r, matiere, geste.Axe, geste.Tranchant, vLame, vObjet, vitesseMinCoupe);
        if (res.issue == PhysiqueCoupe.Issue.Rien) return true;

        // Bombe : elle explose si le tranchant la frappe assez vite, sinon elle rebondit.
        // Fruits des menus et de la galerie (hors réserve) : ils restent en place, un coup de tranchant normal suffit.
        bool bombe = cible.CompareTag(bombTag), menu = lance == null || !cible.TryGetComponent(out ObjetPoole _);
        bool tranchantFranc = res.vTranchant >= vitesseMinCoupe && res.angle <= r.angleMax && vLame.magnitude >= vitesseMinCoupe;
        if (bombe || menu ? tranchantFranc : res.issue == PhysiqueCoupe.Issue.Coupe)
        {
            Ignorer(cible, sliceCooldown);
            if (lance != null && lance.Coince) lance.Relancer();
            SliceObject(cible, contact, vLame.magnitude);
            return true;
        }
        if (!ToucheModele(cible, debutLame, finLame)) return false;

        if (res.issue == PhysiqueCoupe.Issue.Coince && !bombe && !menu)
        {
            if (lance.Coince) return true;
            if (prises.Prendre(lance, geste, contact, res.entame, matiere))
            {
                SonSpatial.Jouer(r.lamePrise, contact, r.volumeRebond);
                Vibrations.EnvoyerA(manette, 0.5f, 0.06f);
                return true;
            }
            // Déjà trois fruits sur la lame : celui-ci rebondit
        }

        Vector3 surLame = geste.Debut.position + Vector3.Project(contact - geste.Debut.position, geste.Axe);
        Vector3 versObjet = Vector3.ProjectOnPlane(collider.bounds.center - surLame, geste.Axe).normalized;
        float approche = Vector3.Dot(vLame - vObjet, versObjet);
        if (approche <= 0.2f) return true;                                          // il s'éloigne déjà, ou simple frôlement
        Ignorer(cible, sliceCooldown);
        if (!menu && !lance.Coince && rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = PhysiqueCoupe.Rebondir(r, matiere, versObjet, vLame, vObjet);
            rb.angularVelocity += Vector3.ClampMagnitude(Vector3.Cross(versObjet, vLame - vObjet), 4f);
        }
        // Plus le choc est lent, plus le son est faible, mais il reste toujours audible
        float force = Mathf.Clamp01(approche / 6f);
        SonSpatial.Jouer(r.ClipRebond(matiere.son), contact, r.volumeRebond * Mathf.Lerp(0.6f, 1f, force), 0.06f);
        Vibrations.EnvoyerA(manette, Mathf.Lerp(0.25f, 0.6f, force), 0.045f);
        return true;
    }

    private Vector3 VitesseAuContact(Vector3 contact) => geste != null ? geste.Vitesse(geste.Place(contact)) : Vector3.zero;

    /// <summary>L'objet n'est plus touché par ce sabre pendant ce temps (il vient d'être coupé, renvoyé ou lancé).</summary>
    public void Ignorer(GameObject cible, float duree)
    {
        if (ignoreJusqua.Count > 200) ignoreJusqua.Clear();
        ignoreJusqua[Cle(cible)] = Time.time + duree;
    }

    // Une instance de la réserve ressert pour plusieurs fruits : c'est le lancer qui compte, pas l'instance.
    // Sans lancer (galerie de debug), le numéro reste à 0 pour tous : c'est l'instance qui les distingue.
    private static long Cle(GameObject cible) =>
        cible.TryGetComponent(out ObjetLance l) && l.NumeroLancer > 0 ? (1L << 40) + l.NumeroLancer : cible.GetInstanceID();

    /// <summary>Fruit pris sur la lame, finalement tranché par l'accélération du sabre.</summary>
    public void FinirCoupe(GameObject cible, Vector3 contact, float vitesse)
    {
        Ignorer(cible, sliceCooldown);
        SliceObject(cible, contact, vitesse);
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

    /// <summary>Coupe sans condition (la décision est prise dans Toucher).</summary>
    public void SliceObject(GameObject target, Vector3 contactPoint) => SliceObject(target, contactPoint, VitesseAuContact(contactPoint).magnitude);

    public void SliceObject(GameObject target, Vector3 contactPoint, float vitesse)
    {
        vitesseCoup = vitesse;
        directionCoup = VitesseAuContact(contactPoint).normalized;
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
        if (hull == null)
        {
            Debug.LogWarning($"[Sabres] {target.name} : aucune moitié calculée. Modèle importé sans « Read/Write » ?");
            return false;
        }

        Rigidbody originalRb = target.GetComponent<Rigidbody>();
        Vector3 originalVelocity = originalRb ? originalRb.linearVelocity : Vector3.zero;
        Vector3 originalAngularVelocity = originalRb ? originalRb.angularVelocity : Vector3.zero;

        if (morceauPrefab != null)
        {
            // Part 2 : les maillages calculés par EzySlice sont posés sur des porte-morceaux réutilisés
            // (position et échelle MONDE du fruit, même pour un fruit rangé dans un parent)
            int sous = hull.upperHull != null ? hull.upperHull.subMeshCount : hull.lowerHull != null ? hull.lowerHull.subMeshCount : 1;
            Material[] mats = target.TryGetComponent(out ObjetLance l) ? l.MateriauxCoupe(crossSectionMaterial, sous) : MateriauxCoupe(target, sous);
            Color interieur = FruitColor(target) ?? Color.red;
            PoserMorceau(hull.upperHull, mats, target.transform, originalVelocity, originalAngularVelocity, interieur);
            PoserMorceau(hull.lowerHull, mats, target.transform, originalVelocity, originalAngularVelocity, interieur);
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

    private void PoserMorceau(Mesh maillage, Material[] mats, Transform original, Vector3 vitesse, Vector3 vitesseAngulaire, Color interieur)
    {
        if (maillage == null) return;
        var go = ReserveObjets.Prendre(morceauPrefab, original.position, original.rotation);
        var m = go.GetComponent<MorceauFruit>();
        m.Habiller(maillage, mats, original.lossyScale, vitesse, vitesseAngulaire);
        m.Trancher(interieur, vitesseCoup, vitesseMinCoupe);

        // La lame écarte les deux moitiés et les entraîne un peu ; elles basculent chacune de leur côté, d'autant
        // plus que le coup est rapide. Plus de rotation au hasard : le geste se lit dans la chute.
        Vector3 cote = m.VersDedans;
        m.Corps.linearVelocity = vitesse + cote * (0.45f + 0.07f * vitesseCoup) + directionCoup * Mathf.Min(1.5f, 0.12f * vitesseCoup);
        m.Corps.angularVelocity = vitesseAngulaire * 0.5f + Vector3.Cross(directionCoup, cote) * Mathf.Lerp(0.8f, 4f, vitesseCoup / 12f);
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
