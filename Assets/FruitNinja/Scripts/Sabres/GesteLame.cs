using UnityEngine;

/// <summary>
/// Mouvement de la lame, mesuré une fois par image et partagé par la découpe, la traînée et le son.
/// Un saut de position (recentrage, téléportation, rotation par crans) n'est pas un coup de sabre : il est ignoré.
/// </summary>
[DefaultExecutionOrder(-50)]
public class GesteLame : MonoBehaviour
{
    [Tooltip("Direction du tranchant dans le repère du sabre (le dos est à l'opposé).")]
    public Vector3 tranchantLocal = Vector3.down;
    // Il faut les deux : une image en retard fausse la vitesse, mais ne déplace pas la lame de 50 cm
    const float VitesseImpossible = 40f, SautMin = 0.5f;

    public Transform Debut { get; private set; }
    public Transform Fin { get; private set; }
    public Vector3 DebutPrecedent { get; private set; }
    public Vector3 FinPrecedente { get; private set; }
    public Vector3 VitesseDebut { get; private set; }
    public Vector3 VitesseFin { get; private set; }
    /// <summary>Faux à la première image et après un saut.</summary>
    public bool Valide { get; private set; }

    bool connu;

    public Vector3 Axe => (Fin.position - Debut.position).normalized;
    /// <summary>Direction du tranchant dans le monde, perpendiculaire à la lame.</summary>
    public Vector3 Tranchant => Vector3.ProjectOnPlane(transform.TransformDirection(tranchantLocal), Axe).normalized;

    public static GesteLame Pour(SwordSlicer s)
    {
        if (!s.TryGetComponent(out GesteLame g)) g = s.gameObject.AddComponent<GesteLame>();
        g.Debut = s.startSlicePoint;
        g.Fin = s.endSlicePoint;
        return g;
    }

    void OnDisable()
    {
        connu = Valide = false;
        VitesseDebut = VitesseFin = Vector3.zero;
        Souffle = 0f;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (Debut == null || Fin == null || dt <= 0f) return;
        Vector3 d = Debut.position, f = Fin.position;
        if (!connu) { DebutPrecedent = d; FinPrecedente = f; }
        Vector3 vd = (d - DebutPrecedent) / dt, vf = (f - FinPrecedente) / dt;
        float pire = Mathf.Max(vd.magnitude, vf.magnitude);
        Valide = connu && (pire < VitesseImpossible || pire * dt < SautMin);
        VitesseDebut = Valide ? vd : Vector3.zero;
        VitesseFin = Valide ? vf : Vector3.zero;
        origineDebut = Valide ? DebutPrecedent : d;
        origineFin = Valide ? FinPrecedente : f;
        DebutPrecedent = d;
        FinPrecedente = f;
        connu = true;

        Vector2 seuils = ReglagesSabre.Actifs.vitesseTrainee;
        float voulu = Mathf.InverseLerp(seuils.x, seuils.y, VitesseFin.magnitude) * Mathf.InverseLerp(0.35f, 0.8f, Alignement);
        Souffle = Valide ? Mathf.Lerp(Souffle, voulu, 1f - Mathf.Exp(-dt / (voulu > Souffle ? 0.02f : 0.045f))) : 0f;
        if (Souffle < 0.01f && voulu <= 0f) Souffle = 0f;
    }

    Vector3 origineDebut, origineFin;
    /// <summary>Position de la lame entre l'image précédente (0) et maintenant (1).</summary>
    public void Pose(float k, out Vector3 debut, out Vector3 fin)
    {
        debut = Vector3.Lerp(origineDebut, Debut.position, k);
        fin = Vector3.Lerp(origineFin, Fin.position, k);
    }
    public float Deplacement => Mathf.Max(Vector3.Distance(origineDebut, Debut.position), Vector3.Distance(origineFin, Fin.position));

    /// <summary>Place d'un point sur la lame : 0 à la garde, 1 à la pointe.</summary>
    public float Place(Vector3 point)
    {
        Vector3 axe = Fin.position - Debut.position;
        return Mathf.Clamp01(Vector3.Dot(point - Debut.position, axe) / Mathf.Max(axe.sqrMagnitude, 1e-6f));
    }

    /// <summary>Vitesse à une place de la lame (la pointe va plus vite que la garde).</summary>
    public Vector3 Vitesse(float place) => Vector3.Lerp(VitesseDebut, VitesseFin, place);

    /// <summary>
    /// Force du souffle de la lame (0 à 1) : UN SEUL déclencheur pour le son du vent et la traînée lumineuse, qui
    /// apparaissent donc toujours ensemble. Une vraie lame ne siffle que dans un geste rapide, tranchant en avant :
    /// rien sous vitesseTrainee.x à la pointe, puis une montée rapide jusqu'à vitesseTrainee.y.
    /// </summary>
    public float Souffle { get; private set; }

    /// <summary>1 si le geste va dans le sens du tranchant, 0 pour le plat ou le dos.</summary>
    public float Alignement
    {
        get
        {
            Vector3 v = Vector3.ProjectOnPlane(VitesseFin, Axe);
            return v.sqrMagnitude < 0.01f ? 0f : Mathf.Clamp01(Vector3.Dot(v.normalized, Tranchant));
        }
    }
}
