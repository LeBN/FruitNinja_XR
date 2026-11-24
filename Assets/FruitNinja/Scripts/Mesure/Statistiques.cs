/// <summary>
/// Compteurs de cycle de vie pour les mesures (Part 1 et Part 2 utilisent exactement les mêmes).
/// Incrémentés par SuiviVie, posé sur les prefabs des objets lancés et des effets :
/// - créations  = Awake (une nouvelle instance existe en mémoire) ;
/// - activations = OnEnable (l'objet entre en jeu, qu'il soit neuf ou réutilisé) ;
/// - réutilisations = activations - créations ;
/// - destructions = OnDestroy (l'instance disparaît de la mémoire).
/// Aucun de ces compteurs n'alloue de mémoire.
/// </summary>
public static class Statistiques
{
    public enum Categorie { Lance = 0, Effet = 1 }

    public static readonly int[] Creations = new int[2];
    public static readonly int[] Activations = new int[2];
    public static readonly int[] Destructions = new int[2];
    public static readonly int[] Actifs = new int[2];
    public static readonly int[] PicActifs = new int[2];

    public static int Existants(Categorie c) => Creations[(int)c] - Destructions[(int)c];
    public static int Inactifs(Categorie c) => Existants(c) - Actifs[(int)c];
    public static int Reutilisations(Categorie c) => Activations[(int)c] - Creations[(int)c];

    public static void Reinitialiser()
    {
        for (int i = 0; i < 2; i++)
        {
            Creations[i] = Activations[i] = Destructions[i] = Actifs[i] = PicActifs[i] = 0;
        }
    }

    /// <summary>Remet à zéro les pics (début d'une nouvelle phase de mesure).</summary>
    public static void ReinitialiserPics()
    {
        for (int i = 0; i < 2; i++) PicActifs[i] = Actifs[i];
    }
}
