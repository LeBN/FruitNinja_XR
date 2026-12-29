using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tous les réglages des coups de sabre au même endroit (asset Resources/ReglagesSabre) : matière de chaque
/// objet, seuils de coupe, couleurs, sons. Les masses, sections, énergies et rebonds sont des ordres de
/// grandeur d'objets réels (pas la taille « cartoon » du jeu), choisis à la main et retouchables ici.
/// </summary>
public class ReglagesSabre : ScriptableObject
{
    public enum Son { Mou, Ferme, Coque, Metal }

    [Serializable]
    public struct Matiere
    {
        [Tooltip("Nom du prefab, ou début du nom.")] public string nom;
        [Tooltip("Masse réelle (kg).")] public float masse;
        [Tooltip("Surface tranchée (cm²).")] public float section;
        [Tooltip("Énergie pour trancher 1 m² (J/m²).")] public float energie;
        [Tooltip("Élasticité du choc (0 = mou, 1 = parfaitement élastique). Effet discret : le jeu n'en rend que 15 % (PhysiqueCoupe.Rebondir), pour que le fruit ne parte pas tout seul.")] [Range(0, 1)] public float rebond;
        public Son son;

        public float SectionM2 => section * 1e-4f;
        /// <summary>Rayon du disque de même section (m).</summary>
        public float Rayon => Mathf.Sqrt(SectionM2 / Mathf.PI);
        /// <summary>Travail pour le trancher en entier (J).</summary>
        public float Travail => energie * SectionM2;
    }

    [Header("Matières")]
    public List<Matiere> matieres = new List<Matiere>();
    public Matiere parDefaut = new Matiere { nom = "defaut", masse = 0.18f, section = 45, energie = 180, rebond = 0.45f, son = Son.Ferme };

    [Header("Lame")]
    [Tooltip("Masse de lame qui participe au choc (kg).")] public float masseLame = 1f;
    [Tooltip("Demi-largeur de la lame (m).")] public float demiLargeur = 0.016f;
    [Tooltip("Écart maximal entre le tranchant et le geste (degrés). Au-delà, c'est le plat ou le dos qui frappe.")]
    [Range(10, 85)] public float angleMax = 60f;
    [Tooltip("Part du fruit entamée à partir de laquelle la lame reste prise dedans.")]
    [Range(0.05f, 0.9f)] public float entameMin = 0.25f;

    [Header("Effets selon la vitesse (m/s, au contact)")]
    [Tooltip("Vitesse où l'intérieur atteint sa luminosité maximale.")] public float vitesseEclatMax = 10f;
    [Tooltip("Luminosité de l'intérieur pour une coupe lente (1 = couleur extérieure).")] public float eclatMin = 0.45f;
    [Tooltip("Lumière propre de la chair à la vitesse maximale ; une coupe lente en garde la part « eclatMin ».")] public float eclatEmission = 0.75f;
    [Tooltip("Au-delà, les bords coupés prennent feu.")] public float vitesseFeu = 7f;
    public float dureeFeu = 1.6f;
    [Tooltip("Vitesse de la pointe où la lame commence à siffler (son et traînée), puis est à son maximum.")]
    public Vector2 vitesseTrainee = new Vector2(6f, 14f);
    [Tooltip("Durée de la traînée à la pointe (s).")] public float dureeTrainee = 0.17f;
    [Tooltip("Courbure du croissant : 1 = triangle, plus grand = la traînée s'allonge surtout vers la pointe.")] [Range(0.5f, 4f)] public float courbeTrainee = 1.7f;

    [Header("Matériaux")]
    public Material materiauFeu;
    public Material materiauTrainee;

    [Header("Sons")]
    [Tooltip("Boucle de souffle de la lame, enregistrée pour 10 m/s : hauteur et volume suivent la vitesse.")]
    public AudioClip souffle;
    [Range(0, 1)] public float volumeSouffle = 0.7f;
    public AudioClip rebondMou, rebondFerme, rebondCoque, rebondMetal, lamePrise;
    [Range(0, 1)] public float volumeRebond = 0.9f;

    static ReglagesSabre actifs;
    public static ReglagesSabre Actifs
    {
        get
        {
            if (actifs == null) actifs = Resources.Load<ReglagesSabre>("ReglagesSabre");
            if (actifs == null)
            {
                actifs = CreateInstance<ReglagesSabre>();
                Debug.LogWarning("[Sabres] Resources/ReglagesSabre introuvable : ni traînée, ni flamme, ni bruits de choc");
            }
            return actifs;
        }
    }

    public Matiere Trouver(GameObject go)
    {
        string n = go.name;
        for (int i = 0; i < matieres.Count; i++)
            if (n.StartsWith(matieres[i].nom, StringComparison.Ordinal)) return matieres[i];
        return parDefaut;
    }

    public AudioClip ClipRebond(Son s) => s == Son.Mou ? rebondMou : s == Son.Coque ? rebondCoque : s == Son.Metal ? rebondMetal : rebondFerme;
}
