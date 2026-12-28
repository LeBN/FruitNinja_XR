using UnityEngine;

/// <summary>
/// Brume de nuit de la scène : la clairière du joueur est claire, une nappe basse commence autour, et un banc de
/// nuages ferme l'horizon. L'objet se place au centre de la clairière.
/// Le volume est calculé une fois dans l'éditeur (bouton « Recalculer », voir PrecalculBrume.cs) ; le jeu ne fait
/// que le lire (BrumeHauteur.hlsl). Les réglages « précalculés » demandent donc de recalculer, les autres non.
/// </summary>
[ExecuteAlways]
[DefaultExecutionOrder(-180)]
public class Brume : MonoBehaviour
{
    public const float Yeux = 1.65f;                                // hauteur des yeux du calcul (m)
    public const float Pres = 2f, Loin = 160f, Pente = 0.25f;       // distances notées, finesse vers l'horizon
    public const float Echelle = 0.5f;                              // lumière la plus vive que la texture sait noter

    [Tooltip("Altitude du sol au point de départ (m).")] public float altitudeSol = 0.5f;
    [Tooltip("Résultat du calcul, propre à la scène.")] public Texture3D volume;

    [Header("Précalculé : voile (l'air de la nuit)")]
    [Tooltip("Densité au sol (1/m).")] [Range(0f, 0.1f)] public float voile = 0.014f;
    [Tooltip("Hauteur sur laquelle il se dissipe (m).")] [Range(2f, 60f)] public float hauteurVoile = 9f;

    [Header("Précalculé : nappe et banc de nuages")]
    [Tooltip("Densité à l'intérieur d'un nuage (1/m).")] [Range(0f, 2f)] public float densite = 0.4f;
    [Tooltip("Épaisseur de la nappe autour de la clairière (m).")] [Range(0f, 6f)] public float epaisseurNappe = 1.6f;
    [Tooltip("Rayon où la nappe commence, puis où elle est complète (m).")] public Vector2 clairiere = new Vector2(2f, 7f);
    [Tooltip("Épaisseur du banc de nuages au loin (m).")] [Range(0f, 40f)] public float epaisseurBanc = 11f;
    [Tooltip("Distance où il commence, puis où il est complet (m).")] public Vector2 banc = new Vector2(22f, 65f);
    [Tooltip("Taille des bourrelets : nappe, banc (m).")] public Vector2 bourrelets = new Vector2(2.2f, 8f);
    [Tooltip("Relief du dessus des nuages.")] [Range(0f, 1f)] public float relief = 0.85f;
    [Tooltip("Bords effilochés.")] [Range(0f, 1f)] public float effilochage = 0.5f;
    [Tooltip("Une autre valeur donne d'autres nuages.")] [Range(0f, 20f)] public float graine = 3f;

    [Header("Précalculé : lumière (avant l'effet pellicule)")]
    [Tooltip("Lumière du ciel : elle arrive d'en haut et s'éteint vers le sol.")] public Color ciel = new Color(0.05f, 0.19f, 0.42f);
    [Range(0f, 4f)] public float forceCiel = 0.92f;
    [Tooltip("Lumière de la lune sur la brume.")] public Color lune = new Color(0.27f, 0.49f, 0.88f);
    [Tooltip("La même, quand on regarde vers la lune.")] public Color luneProche = new Color(0.95f, 0.55f, 0.45f);
    [Range(0f, 1f)] public float forceLune = 0.15f;
    [Tooltip("Force des ombres d'arbres dans la brume (rais de lune).")] [Range(0f, 1f)] public float ombreArbres = 0.8f;
    [Tooltip("Direction de la lune dans le ciel.")] public Vector3 directionLune = new Vector3(-0.564f, 0.404f, 0.72f);
    [Tooltip("Taille de la texture : directions, hauteurs du regard, distances.")] public Vector3Int precision = new Vector3Int(1024, 128, 16);

    [Header("En direct")]
    [Tooltip("Part de couleur que perdent les objets lointains : la nuit efface les couleurs.")] [Range(0f, 1f)] public float perteCouleur = 0.9f;
    [Tooltip("Distance à laquelle cette perte est nette (m).")] [Range(2f, 60f)] public float distancePerte = 9f;
    [Tooltip("Les objets lointains s'assombrissent en silhouettes.")] [Range(0f, 1f)] public float silhouettes = 0.45f;
    [Tooltip("Lent mouvement de la brume.")] [Range(0f, 3f)] public float souffle = 1f;
    [Tooltip("Fumée au ras du sol : densité, hauteur (m).")] [Range(0f, 4f)] public float fumee = 1.3f;
    [Range(0.05f, 1f)] public float hauteurFumee = 0.25f;
    [Tooltip("Dessin de la fumée.")] public Texture2D nuages;
    [Tooltip("Halo rouge de pellicule autour de la lune.")] public Color aureole = new Color(0.45f, 0.10f, 0.06f);
    [Tooltip("Finesse de ce halo.")] [Range(20f, 2000f)] public float finesseAureole = 1500f;

    static readonly int IdActive = Shader.PropertyToID("_BrumeActive"), IdVolume = Shader.PropertyToID("_BrumeVolume"), IdLecture = Shader.PropertyToID("_BrumeLecture"),
                        IdCentre = Shader.PropertyToID("_BrumeCentre"), IdFumee = Shader.PropertyToID("_BrumeFumee"), IdNuages = Shader.PropertyToID("_BrumeNuages"),
                        IdCiel = Shader.PropertyToID("_BrumeCiel"), IdAureole = Shader.PropertyToID("_BrumeAureole"), IdDirection = Shader.PropertyToID("_BrumeLuneDir");

    void OnEnable()
    {
        Parametres.Change += Appliquer;         // l'option « Effet pellicule » change la couleur du brouillard d'Unity
        Appliquer();
    }

    void OnDisable()
    {
        Parametres.Change -= Appliquer;
        Shader.SetGlobalVector(IdActive, Vector4.zero);
    }

    void OnValidate() { if (isActiveAndEnabled) Appliquer(); }

    public void Appliquer()
    {
        Shader.SetGlobalVector(IdActive, new Vector4(volume != null ? 1f : 0f, perteCouleur, 1f / distancePerte, souffle));
        if (volume != null)
        {
            Shader.SetGlobalTexture(IdVolume, volume);
            float tranches = volume.depth;
            Shader.SetGlobalVector(IdLecture, new Vector4((tranches - 1f) / tranches / Mathf.Log(Loin / Pres, 2f), 0.5f / tranches, Pente, Echelle));
        }
        Vector3 yeux = transform.position;
        yeux.y = altitudeSol + Yeux;
        Shader.SetGlobalVector(IdCentre, new Vector4(yeux.x, yeux.y, yeux.z, 1f / Pres));
        Shader.SetGlobalVector(IdFumee, new Vector4(fumee, hauteurFumee, altitudeSol, silhouettes));
        Shader.SetGlobalTexture(IdNuages, nuages != null ? nuages : Texture2D.grayTexture);
        Shader.SetGlobalVector(IdCiel, ciel.linear * forceCiel);
        Vector4 a = aureole.linear;
        a.w = finesseAureole;
        Shader.SetGlobalVector(IdAureole, a);
        Shader.SetGlobalVector(IdDirection, directionLune.normalized);

        // Objets qui n'utilisent pas ce calcul (fruits, particules) : brouillard d'Unity, réglé sur le voile
        RenderSettings.fog = voile > 0f;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = voile;
        RenderSettings.fogColor = TryGetComponent(out Pellicule film) && film.isActiveAndEnabled ? film.Convertir(ciel) : ciel;
    }
}
