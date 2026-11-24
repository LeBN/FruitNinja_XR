using UnityEngine;

/// <summary>
/// Point d'entrée unique des effets temporaires du jeu. Les prefabs d'effets sont fournis par le
/// chargeur Addressables de la scène (variante PCVR ou Quest) ; chaque déclenchement prend une
/// instance dans la réserve, la place et la relance. Si un effet n'est pas chargé (chargement en
/// cours ou échoué), le déclenchement est simplement ignoré : le jeu continue sans cet effet.
/// </summary>
public static class EffetsJeu
{
    public enum Type { Jus = 0, Explosion = 1 }

    static readonly GameObject[] prefabs = new GameObject[2];

    public static void Enregistrer(Type type, GameObject prefab) => prefabs[(int)type] = prefab;

    public static void Retirer(Type type) => prefabs[(int)type] = null;

    public static GameObject Prefab(Type type) => prefabs[(int)type];

    public static bool Disponible(Type type) => prefabs[(int)type] != null;

    /// <summary>Joue l'effet à une position, éventuellement teinté (jus à la couleur du fruit).</summary>
    public static GameObject Jouer(Type type, Vector3 position, Color? teinte = null)
    {
        var prefab = prefabs[(int)type];
        if (prefab == null) return null;
        return JouerPrefab(prefab, position, teinte);
    }

    /// <summary>Joue n'importe quel prefab d'effet réutilisable (fumée des canons, galerie de debug...).</summary>
    public static GameObject JouerPrefab(GameObject prefab, Vector3 position, Color? teinte = null)
    {
        var go = ReserveObjets.Prendre(prefab, position, Quaternion.identity);
        if (go != null && teinte.HasValue && go.TryGetComponent(out EffetPoole e)) e.Teinter(teinte.Value);
        return go;
    }
}
