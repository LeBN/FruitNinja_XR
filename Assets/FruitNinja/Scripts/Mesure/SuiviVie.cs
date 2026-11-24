using UnityEngine;

/// <summary>
/// Posé sur les prefabs des fruits, de la bombe et des effets : alimente Statistiques
/// (créations, activations, destructions, objets actifs). Sert uniquement aux mesures.
/// </summary>
[DefaultExecutionOrder(-1000)]
public class SuiviVie : MonoBehaviour
{
    public Statistiques.Categorie categorie;
    private bool actif;

    /// <summary>Vrai pendant qu'une réserve crée une instance (activation technique, pas une utilisation).</summary>
    public static bool Suspendu;

    private void Awake() => Statistiques.Creations[(int)categorie]++;

    private void OnEnable()
    {
        if (Suspendu) return;
        int c = (int)categorie;
        Statistiques.Activations[c]++;
        Statistiques.Actifs[c]++;
        if (Statistiques.Actifs[c] > Statistiques.PicActifs[c]) Statistiques.PicActifs[c] = Statistiques.Actifs[c];
        actif = true;
    }

    private void OnDisable()
    {
        if (!actif) return;
        Statistiques.Actifs[(int)categorie]--;
        actif = false;
    }

    private void OnDestroy() => Statistiques.Destructions[(int)categorie]++;
}
