using UnityEngine;

/// <summary>
/// Réglages de l'effet « pellicule des années 80 » (shader Pellicule.hlsl), appliqué aux matériaux du décor.
/// Coupé par l'option « Effet pellicule » des Paramètres : il ne reste alors que l'exposition et la courbe de film.
/// </summary>
[ExecuteAlways]
[DefaultExecutionOrder(-190)]
public class Pellicule : MonoBehaviour
{
    [Tooltip("Luminosité du décor avant la courbe de film.")] [Range(0.2f, 5f)] public float exposition = 1.7f;
    [Tooltip("Couleur que prend le noir complet : vert-bleu sombre.")] public Color noir = new Color32(18, 27, 27, 255);
    [Tooltip("Couleur que prend le blanc complet.")] public Color blanc = new Color32(250, 238, 226, 255);
    [Tooltip("Glissement des verts vers le bleu (bleu pétrole).")] [Range(0f, 1f)] public float petrole = 0.22f;
    [Header("Grain")]
    [Range(0f, 0.3f)] public float grain = 0.1f;
    [Tooltip("Taille du motif, en tangente de l'angle de vue (0,26 : un grain d'environ un pixel dans un Quest 3).")] [Range(0.05f, 1f)] public float taille = 0.26f;
    [Tooltip("Images par seconde du grain (24 au cinéma).")] [Range(0f, 72f)] public float cadence = 24f;
    public Texture2D texture;
    [Header("Bords")]
    [Tooltip("Assombrissement des bords de l'image.")] [Range(0f, 1f)] public float bords = 0.25f;

    static readonly int IdNoir = Shader.PropertyToID("_PelliculeNoir"), IdBlanc = Shader.PropertyToID("_PelliculeBlanc"), IdGrain = Shader.PropertyToID("_PelliculeGrain"),
                        IdBords = Shader.PropertyToID("_PelliculeBords"), IdTexture = Shader.PropertyToID("_PelliculeTexture");
    int image = -1;

    static bool Active => !Application.isPlaying || Parametres.EffetPellicule;

    void OnEnable()
    {
        Parametres.Change += Appliquer;
        Appliquer();
    }

    void OnDisable()
    {
        Parametres.Change -= Appliquer;
        Shader.SetGlobalVector(IdNoir, Vector4.zero);
    }

    void OnValidate()
    {
        if (!isActiveAndEnabled) return;
        Appliquer();
        if (TryGetComponent(out Brume brume) && brume.isActiveAndEnabled) brume.Appliquer();     // la couleur du brouillard des fruits en dépend
    }

    public void Appliquer()
    {
        bool film = Active;
        Vector4 n = film ? Racine(noir) : Vector4.zero, b = film ? Racine(blanc) : Vector4.one;
        n.w = exposition;
        b.w = film ? petrole : 0f;
        Shader.SetGlobalVector(IdNoir, n);
        Shader.SetGlobalVector(IdBlanc, b);
        Shader.SetGlobalVector(IdBords, new Vector4(film ? bords : 0f, 0f, 0f, 0f));
        Shader.SetGlobalTexture(IdTexture, texture != null ? texture : Texture2D.grayTexture);
        Grain();
    }

    void Update()
    {
        if (!Application.isPlaying || cadence <= 0f) return;
        int i = (int)(Time.time * cadence);
        if (i == image) return;
        image = i;
        Grain();
    }

    // Une nouvelle image de grain : la même texture, décalée au hasard
    void Grain() => Shader.SetGlobalVector(IdGrain, new Vector4(Active ? grain : 0f, taille, Random.value, Random.value));

    static Vector4 Racine(Color c)
    {
        c = c.linear;
        return new Vector4(Mathf.Sqrt(c.r), Mathf.Sqrt(c.g), Mathf.Sqrt(c.b), 0f);
    }

    /// <summary>Même calcul que le shader, sans grain ni bords : couleur du brouillard d'Unity (fruits).</summary>
    public Color Convertir(Color srgb)
    {
        Color c = srgb.linear * exposition;
        float Film(float x) => Mathf.Sqrt(Mathf.Clamp01(x * (2.51f * x + 0.03f) / (x * (2.43f * x + 0.59f) + 0.14f)));
        Vector3 s = new Vector3(Film(c.r), Film(c.g), Film(c.b));
        Vector4 n = Vector4.zero, b = Vector4.one;
        if (Active) { s.y = Mathf.Lerp(s.y, s.z, petrole); n = Racine(noir); b = Racine(blanc); }
        s = new Vector3(Mathf.Lerp(n.x, b.x, s.x), Mathf.Lerp(n.y, b.y, s.y), Mathf.Lerp(n.z, b.z, s.z));
        return new Color(s.x * s.x, s.y * s.y, s.z * s.z, 1f).gamma;
    }
}
