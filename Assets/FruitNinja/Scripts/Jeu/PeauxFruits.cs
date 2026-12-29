using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Peau réaliste de chaque fruit dans le décor détaillé (relief, rugosité, reflets : shader FruitRealiste).
/// Les fruits du pack partagent un seul matériau : comme pour le jus, on reconnaît donc le fruit à son maillage.
/// La forme, les couleurs et la coupe ne changent pas ; dans le décor low poly, rien n'est modifié.
/// </summary>
public class PeauxFruits : ScriptableObject
{
    public const string Nom = "PeauxFruits";

    [Serializable]
    public struct Entree
    {
        public Mesh maillage;
        public Material peau;
    }

    [Tooltip("Matériau du pack à remplacer. La pomme d'or et les fantômes en ont un autre : ils sont ignorés.")]
    public Material origine;
    public List<Entree> fruits = new List<Entree>();

    static PeauxFruits table;

    /// <summary>À appeler au réveil d'un fruit, avant sa première coupe.</summary>
    public static void Habiller(GameObject fruit)
    {
        if (!Decor.Detaille || !fruit.TryGetComponent(out Renderer rendu) || !fruit.TryGetComponent(out MeshFilter filtre)) return;
        if (table == null) table = Resources.Load<PeauxFruits>(Nom);
        if (table == null) { Debug.LogWarning($"[Fruits] Resources/{Nom} introuvable : les fruits gardent leur peau d'origine"); return; }
        if (rendu.sharedMaterial != table.origine) return;
        foreach (var e in table.fruits)
            if (e.maillage == filtre.sharedMesh) { rendu.sharedMaterial = e.peau; return; }
    }
}
