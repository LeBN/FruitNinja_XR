using UnityEngine;

/// <summary>
/// Souffle de la lame, calculé en continu à partir de sa vitesse (plus de sons « grave » ou « aigu » déclenchés).
/// Une lame qui fend l'air crée des tourbillons dont la fréquence est proportionnelle à la vitesse
/// (f = St · v / épaisseur, St ≈ 0,2) et dont le bruit augmente très vite avec elle : inaudible dans un geste
/// lent, net dans un vrai coup. Une boucle de souffle, préparée pour 10 m/s, est jouée en permanence : sa hauteur
/// suit v, son volume suit GesteLame.Souffle, comme la traînée. Le son et la lumière vont donc toujours ensemble.
/// </summary>
[DefaultExecutionOrder(50)]
public class SwordSwingSound : MonoBehaviour
{
    const float Reference = 10f;            // m/s à la pointe : vitesse de la boucle enregistrée
    [Tooltip("Le volume suit la force du souffle à cette puissance.")]
    public float puissance = 1.4f;
    [Tooltip("Hauteur quand le plat de la lame est en avant : plus large, donc plus grave.")]
    [Range(0.3f, 1f)] public float hauteurPlat = 0.6f;

    AudioSource source;
    GesteLame geste;
    float volume, hauteur = 0.3f;

    public float Volume => volume;
    public float Hauteur => hauteur;

    void Start()
    {
        var r = ReglagesSabre.Actifs;
        if (!TryGetComponent(out SwordSlicer s) || r.souffle == null) { enabled = false; return; }
        geste = GesteLame.Pour(s);
        // Le bruit vient surtout du bout de la lame, la partie la plus rapide
        var go = new GameObject("Souffle");
        go.transform.SetParent(s.endSlicePoint, false);
        source = go.AddComponent<AudioSource>();
        SonSpatial.Configurer3D(source, 0.5f, 12f);
        source.clip = r.souffle;
        source.loop = true;
        source.volume = 0f;
        source.time = Random.value * r.souffle.length * 0.99f;
        source.Play();
    }

    void OnEnable()
    {
        if (source != null) source.Play();
    }

    void OnDisable() => volume = 0f;

    void Update()
    {
        float dt = Time.deltaTime;
        if (source == null || dt <= 0f) return;
        volume = Mathf.Pow(geste.Souffle, puissance);
        float h = Mathf.Clamp(geste.VitesseFin.magnitude / Reference * Mathf.Lerp(hauteurPlat, 1f, geste.Alignement), 0.25f, 2.2f);
        hauteur = Mathf.Lerp(hauteur, h, 1f - Mathf.Exp(-dt / 0.03f));          // ne suit pas les tremblements de la manette
        source.volume = volume * ReglagesSabre.Actifs.volumeSouffle * Parametres.VolumeEffets;
        source.pitch = hauteur;
    }
}
