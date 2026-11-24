using UnityEngine;

/// <summary>
/// Effet temporaire réutilisable (instance complète du prefab FX, pas les particules une à une).
/// À chaque utilisation : les couleurs d'origine des Particle Systems sont rétablies (la teinte du jus
/// est recalculée depuis elles, elle ne s'accumule plus), les particules de l'utilisation précédente
/// sont effacées, les lumières remises à leur intensité, puis l'effet est relancé. Quand toutes les
/// particules sont mortes (ou après une durée maximale), l'effet retourne dans sa réserve.
/// </summary>
public class EffetPoole : MonoBehaviour, IReinitialisable
{
    [Tooltip("Durée maximale avant le retour forcé à la réserve (s).")]
    public float dureeMax = 3f;

    ParticleSystem[] systemes;
    ParticleSystem.MinMaxGradient[] couleursOrigine;
    ParticleSystem[] racines;
    Light[] lumieres;
    float[] intensites;
    bool[] lumieresActives;
    float debut;
    bool pret;

    void Capturer()
    {
        if (pret) return;
        systemes = GetComponentsInChildren<ParticleSystem>(true);
        couleursOrigine = new ParticleSystem.MinMaxGradient[systemes.Length];
        int n = 0;
        for (int i = 0; i < systemes.Length; i++)
        {
            couleursOrigine[i] = systemes[i].main.startColor;
            if (EstRacine(systemes[i])) n++;
        }
        racines = new ParticleSystem[n];
        n = 0;
        for (int i = 0; i < systemes.Length; i++) if (EstRacine(systemes[i])) racines[n++] = systemes[i];
        lumieres = GetComponentsInChildren<Light>(true);
        intensites = new float[lumieres.Length];
        lumieresActives = new bool[lumieres.Length];
        for (int i = 0; i < lumieres.Length; i++) { intensites[i] = lumieres[i].intensity; lumieresActives[i] = lumieres[i].enabled; }
        pret = true;
    }

    // Un système « racine » n'a pas de système parent dans l'effet : le relancer relance ses enfants.
    bool EstRacine(ParticleSystem ps)
    {
        if (ps.transform == transform) return true;
        for (var t = ps.transform.parent; t != null; t = t.parent)
        {
            if (t.TryGetComponent<ParticleSystem>(out _)) return false;
            if (t == transform) break;
        }
        return true;
    }

    void Awake() => Capturer();

    public void OnPrendre()
    {
        Capturer();
        debut = Time.time;
        for (int i = 0; i < systemes.Length; i++)
        {
            var main = systemes[i].main;
            main.startColor = couleursOrigine[i];
        }
        for (int i = 0; i < lumieres.Length; i++) { lumieres[i].intensity = intensites[i]; lumieres[i].enabled = lumieresActives[i]; }
        for (int i = 0; i < racines.Length; i++)
        {
            racines[i].Clear(true);
            racines[i].Play(true);
        }
    }

    public void OnRendre()
    {
        if (!pret) return;
        for (int i = 0; i < racines.Length; i++) racines[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    /// <summary>Teinte l'effet à partir de ses couleurs d'origine (jus de la couleur du fruit).</summary>
    public void Teinter(Color teinte)
    {
        for (int i = 0; i < systemes.Length; i++)
        {
            var main = systemes[i].main;
            var c = couleursOrigine[i].color;
            main.startColor = new Color(teinte.r * c.r, teinte.g * c.g, teinte.b * c.b, c.a);
        }
    }

    void Update()
    {
        float age = Time.time - debut;
        if (age < 0.1f) return;
        bool vivant = false;
        for (int i = 0; i < racines.Length && !vivant; i++) vivant = racines[i].IsAlive(true);
        if (!vivant || age > dureeMax) ReserveObjets.Rendre(gameObject);
    }
}
