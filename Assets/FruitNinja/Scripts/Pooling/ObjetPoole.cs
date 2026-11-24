using UnityEngine;

/// <summary>
/// Ajouté à chaque instance créée par la réserve : retient l'état d'origine de l'objet (celui du
/// prefab) et le rétablit à chaque réutilisation : position, rotation, échelle, vitesses linéaire et
/// angulaire, réglages physiques, collisions, apparence (renderers), puis les composants
/// IReinitialisable remettent leurs propres données à zéro.
/// </summary>
public class ObjetPoole : MonoBehaviour
{
    public ReserveObjets.Pool Pool { get; private set; }
    public bool EnReserve { get; internal set; }

    Vector3 echelle;
    Rigidbody corps;
    bool cinematique, gravite;
    RigidbodyInterpolation interpolation;
    Collider[] collisions;
    bool[] collisionsActives;
    Renderer[] rendus;
    bool[] rendusActifs;
    IReinitialisable[] reinitialisables;

    internal void Capturer(ReserveObjets.Pool pool)
    {
        Pool = pool;
        echelle = transform.localScale;
        if (TryGetComponent(out corps))
        {
            cinematique = corps.isKinematic;
            gravite = corps.useGravity;
            interpolation = corps.interpolation;
        }
        collisions = GetComponentsInChildren<Collider>(true);
        collisionsActives = new bool[collisions.Length];
        for (int i = 0; i < collisions.Length; i++) collisionsActives[i] = collisions[i].enabled;
        rendus = GetComponentsInChildren<Renderer>(true);
        rendusActifs = new bool[rendus.Length];
        for (int i = 0; i < rendus.Length; i++) rendusActifs[i] = rendus[i].enabled;
        reinitialisables = GetComponentsInChildren<IReinitialisable>(true);
    }

    /// <summary>Avant l'activation : place l'objet et lui rend son échelle d'origine.</summary>
    internal void Preparer(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        transform.localScale = echelle;
    }

    /// <summary>Après l'activation : physique, collisions, apparence et données de jeu remises à zéro.</summary>
    internal void Activer()
    {
        if (corps != null)
        {
            corps.isKinematic = cinematique;
            corps.useGravity = gravite;
            corps.interpolation = interpolation;
            if (!corps.isKinematic)
            {
                corps.linearVelocity = Vector3.zero;
                corps.angularVelocity = Vector3.zero;
            }
            corps.position = transform.position;
            corps.rotation = transform.rotation;
        }
        for (int i = 0; i < collisions.Length; i++) if (collisions[i] != null) collisions[i].enabled = collisionsActives[i];
        for (int i = 0; i < rendus.Length; i++) if (rendus[i] != null) rendus[i].enabled = rendusActifs[i];
        for (int i = 0; i < reinitialisables.Length; i++) reinitialisables[i].OnPrendre();
    }

    /// <summary>Avant la désactivation : les composants arrêtent ce qu'ils faisaient (particules, minuteurs...).</summary>
    internal void Desactiver()
    {
        for (int i = 0; i < reinitialisables.Length; i++) reinitialisables[i].OnRendre();
        if (corps != null && !corps.isKinematic)
        {
            corps.linearVelocity = Vector3.zero;
            corps.angularVelocity = Vector3.zero;
        }
    }
}
