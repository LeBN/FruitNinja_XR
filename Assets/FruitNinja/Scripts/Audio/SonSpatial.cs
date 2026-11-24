using UnityEngine;

/// <summary>
/// Sons d'effets en 3D : chaque son est joué depuis l'endroit où il se produit
/// (point de coupe, lanceur, chariot...), avec une atténuation selon la distance.
/// La musique et l'ambiance restent en 2D (fond sonore, pas de position dans la scène).
/// </summary>
public static class SonSpatial
{
    public const float DistanceMin = 0.6f;
    public const float DistanceMax = 20f;

    /// <summary>Joue un son à une position, sur une source 3D temporaire.</summary>
    public static AudioSource Jouer(AudioClip clip, Vector3 position, float volume = 1f, float variationPitch = 0.05f)
    {
        if (clip == null) return null;
        // Part 2 : source sonore réutilisée (réserve) au lieu d'un GameObject créé puis détruit par son
        var go = ReserveObjets.Prendre(Modele, position, Quaternion.identity);
        var son = go.GetComponent<SonPoole>();
        son.Lancer(clip, volume * Parametres.VolumeEffets, 1f + Random.Range(-variationPitch, variationPitch));
        return son.Source;
    }

    static GameObject modele;

    /// <summary>Modèle (inactif, conservé entre les scènes) des sources sonores réutilisables.</summary>
    static GameObject Modele
    {
        get
        {
            if (modele != null) return modele;
            modele = new GameObject("Modele_Son3D");
            modele.SetActive(false);
            Object.DontDestroyOnLoad(modele);
            Configurer3D(modele.AddComponent<AudioSource>());
            modele.AddComponent<SonPoole>();
            return modele;
        }
    }

    /// <summary>Joue un son choisi au hasard dans une liste.</summary>
    public static AudioSource JouerAuHasard(AudioClip[] clips, Vector3 position, float volume = 1f)
    {
        if (clips == null || clips.Length == 0) return null;
        return Jouer(clips[Random.Range(0, clips.Length)], position, volume);
    }

    /// <summary>Règle une source existante en son 3D.</summary>
    public static void Configurer3D(AudioSource source, float distanceMin = DistanceMin, float distanceMax = DistanceMax)
    {
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = distanceMin;
        source.maxDistance = distanceMax;
        source.dopplerLevel = 0f;
    }
}
