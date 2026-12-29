using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Couleur du jus de chaque fruit. Tous les fruits partagent un même matériau blanc et une texture en
/// palette : la couleur visible dépend donc du maillage, pas du matériau. Elle est calculée une fois dans
/// l'éditeur (menu « Fruity Ninja > Calculer les couleurs du jus ») et peut être retouchée à la main ici.
/// </summary>
public class CouleursJus : ScriptableObject
{
    public const string Nom = "CouleursJus";

    [Serializable]
    public struct Entree
    {
        public string nom;
        public Mesh maillage;
        public Color couleur;
    }

    public List<Entree> fruits = new List<Entree>();

    static CouleursJus table;

    /// <summary>Couleur du jus pour ce maillage ; faux s'il n'est pas dans la table.</summary>
    public static bool Trouver(Mesh maillage, out Color couleur)
    {
        if (table == null) table = Resources.Load<CouleursJus>(Nom);
        couleur = Color.white;
        if (table == null) Debug.LogWarning($"[Sabres] Resources/{Nom} introuvable : jus blanc pour tous les fruits");
        if (table == null || maillage == null) return false;
        foreach (var e in table.fruits)
            if (e.maillage == maillage) { couleur = e.couleur; return true; }
        return false;
    }
}
