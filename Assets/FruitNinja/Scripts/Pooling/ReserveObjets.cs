using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

/// <summary>
/// Composant d'un objet réutilisable qui doit remettre son propre état à zéro (données de jeu, effets...).
/// </summary>
public interface IReinitialisable
{
    /// <summary>Appelé quand l'objet sort de la réserve, une fois actif et replacé.</summary>
    void OnPrendre();
    /// <summary>Appelé juste avant que l'objet retourne dans la réserve (encore actif).</summary>
    void OnRendre();
}

/// <summary>
/// Réserve d'objets (Object Pooling) de la scène : un pool par prefab, construit sur
/// <see cref="ObjectPool{T}"/> de Unity.
///
/// - Prendre : réutilise en priorité une instance inactive du prefab demandé ; n'en crée une que si
///   aucune n'est libre. L'instance est replacée et remise à zéro (ObjetPoole + IReinitialisable).
/// - Rendre : désactive l'objet et le remet dans son pool (retour au pool, pas de destruction).
/// - Destruction définitive : quand le pool dépasse sa taille maximale, quand on vide un pool
///   (libération des ressources Addressables) ou quand la scène se ferme.
/// La réserve appartient à la scène : elle est détruite avec elle, et ses instances aussi.
/// </summary>
[DefaultExecutionOrder(-500)]
public class ReserveObjets : MonoBehaviour
{
    /// <summary>Un pool : un prefab, ses instances et ses compteurs.</summary>
    public class Pool
    {
        public GameObject prefab;
        public ObjectPool<ObjetPoole> pool;
        public Transform rangement;
        public readonly List<ObjetPoole> instances = new List<ObjetPoole>(16);
        public int creations, prises, reutilisations, rendus, destructions, picActifs;
        public int Actifs => pool.CountActive;
        public int Inactifs => pool.CountInactive;
        public int Total => instances.Count;
    }

    [Tooltip("Au-delà, une instance rendue est détruite au lieu d'être gardée.")]
    public int tailleMax = 48;

    static ReserveObjets instance;
    readonly Dictionary<GameObject, Pool> pools = new Dictionary<GameObject, Pool>();
    readonly List<Pool> liste = new List<Pool>();
    static readonly List<ObjetPoole> tampon = new List<ObjetPoole>(64);

    /// <summary>Réserve de la scène active (créée à la première demande).</summary>
    public static ReserveObjets Instance
    {
        get
        {
            if (instance == null) instance = new GameObject("ReserveObjets").AddComponent<ReserveObjets>();
            return instance;
        }
    }

    public static bool Existe => instance != null;

    /// <summary>Pools existants (lecture seule, pour l'affichage et les mesures).</summary>
    public IReadOnlyList<Pool> Pools => liste;

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
    }

    void OnDestroy()
    {
        if (instance != this) return;
        // Fin de la scène : destruction définitive de toutes les instances
        for (int i = liste.Count - 1; i >= 0; i--) DetruireInstances(liste[i], false);
        liste.Clear();
        pools.Clear();
        instance = null;
    }

    // ------------------------------------------------------------------ API statique

    public static GameObject Prendre(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        if (prefab == null) return null;
        return Instance.PrendreInterne(prefab, position, rotation);
    }

    /// <summary>Rend un objet à son pool ; un objet qui ne vient pas d'un pool est détruit.</summary>
    public static void Rendre(GameObject go)
    {
        if (go == null) return;
        if (!go.TryGetComponent(out ObjetPoole o) || o.Pool == null || instance == null) { Destroy(go); return; }
        if (o.EnReserve) return;                 // déjà rendu : on ignore (pas de double retour)
        o.Pool.pool.Release(o);
    }

    /// <summary>Prépare n instances inactives du prefab (stock initial, pendant le chargement).</summary>
    public static void Prechauffer(GameObject prefab, int n)
    {
        if (prefab == null || n <= 0) return;
        var p = Instance.Obtenir(prefab);
        int manque = n - p.Total;
        if (manque <= 0) return;
        tampon.Clear();
        for (int i = 0; i < manque; i++) tampon.Add(p.pool.Get());
        for (int i = 0; i < tampon.Count; i++) p.pool.Release(tampon[i]);
        p.prises -= manque;                          // le préchauffage ne compte pas comme une utilisation
        p.rendus -= manque;
        tampon.Clear();
    }

    /// <summary>Rend à leur pool tous les objets actifs qui vérifient la condition (fin de partie, bombe...).</summary>
    public static void RendreTous(System.Predicate<ObjetPoole> condition)
    {
        if (instance == null) return;
        tampon.Clear();
        foreach (var p in instance.liste)
            foreach (var o in p.instances)
                if (o != null && !o.EnReserve && condition(o)) tampon.Add(o);
        for (int i = 0; i < tampon.Count; i++) Rendre(tampon[i].gameObject);
        tampon.Clear();
    }

    /// <summary>
    /// Détruit définitivement toutes les instances d'un prefab (actives comprises) et supprime son pool.
    /// À appeler AVANT de libérer la ressource Addressables du prefab.
    /// </summary>
    public static void Vider(GameObject prefab, bool immediat)
    {
        if (instance == null || prefab == null || !instance.pools.TryGetValue(prefab, out var p)) return;
        instance.DetruireInstances(p, immediat);
        instance.pools.Remove(prefab);
        instance.liste.Remove(p);
        if (p.rangement != null) { if (immediat) DestroyImmediate(p.rangement.gameObject); else Destroy(p.rangement.gameObject); }
    }

    public static Pool Statistiques(GameObject prefab) =>
        instance != null && prefab != null && instance.pools.TryGetValue(prefab, out var p) ? p : null;

    // ------------------------------------------------------------------ interne

    Pool Obtenir(GameObject prefab)
    {
        if (pools.TryGetValue(prefab, out var p)) return p;
        p = new Pool { prefab = prefab };
        p.rangement = new GameObject("Reserve_" + prefab.name).transform;
        p.rangement.SetParent(transform, false);
        var pp = p;
        p.pool = new ObjectPool<ObjetPoole>(
            createFunc: () => Creer(pp),
            actionOnGet: o => { o.EnReserve = false; pp.prises++; },
            actionOnRelease: o => Ranger(pp, o),
            actionOnDestroy: o => Detruire(pp, o, false),
            collectionCheck: Debug.isDebugBuild,
            defaultCapacity: 8,
            maxSize: tailleMax);
        pools.Add(prefab, p);
        liste.Add(p);
        return p;
    }

    ObjetPoole Creer(Pool p)
    {
        // Instanciation active puis désactivation immédiate : Awake s'exécute une fois, ici ;
        // les compteurs d'activation (SuiviVie) ne comptent pas cette mise en place.
        SuiviVie.Suspendu = true;
        var go = Instantiate(p.prefab, p.rangement);
        go.name = p.prefab.name;
        if (!go.TryGetComponent(out ObjetPoole o)) o = go.AddComponent<ObjetPoole>();
        o.Capturer(p);
        go.SetActive(false);
        SuiviVie.Suspendu = false;
        o.EnReserve = true;
        p.instances.Add(o);
        p.creations++;
        return o;
    }

    GameObject PrendreInterne(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        var p = Obtenir(prefab);
        bool reutilise = p.pool.CountInactive > 0;
        var o = p.pool.Get();
        if (reutilise) p.reutilisations++;
        o.Preparer(position, rotation);
        o.gameObject.SetActive(true);
        o.Activer();
        if (p.pool.CountActive > p.picActifs) p.picActifs = p.pool.CountActive;
        return o.gameObject;
    }

    void Ranger(Pool p, ObjetPoole o)
    {
        o.Desactiver();
        o.gameObject.SetActive(false);
        o.EnReserve = true;
        p.rendus++;
    }

    void Detruire(Pool p, ObjetPoole o, bool immediat)
    {
        if (o == null) return;
        p.instances.Remove(o);
        p.destructions++;
        if (immediat) DestroyImmediate(o.gameObject); else Destroy(o.gameObject);
    }

    void DetruireInstances(Pool p, bool immediat)
    {
        tampon.Clear();
        tampon.AddRange(p.instances);
        for (int i = 0; i < tampon.Count; i++)
        {
            var o = tampon[i];
            if (o == null) continue;
            if (!o.EnReserve) o.Desactiver();
            p.destructions++;
            if (immediat) DestroyImmediate(o.gameObject); else Destroy(o.gameObject);
        }
        p.instances.Clear();
        tampon.Clear();
        // Les instances sont déjà détruites : on vide le pool sans rappeler actionOnDestroy sur elles
        p.pool = new ObjectPool<ObjetPoole>(() => Creer(p), o => { o.EnReserve = false; p.prises++; }, o => Ranger(p, o), o => Detruire(p, o, false), Debug.isDebugBuild, 8, tailleMax);
    }
}
