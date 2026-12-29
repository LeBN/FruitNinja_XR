using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Interface en 3D du décor détaillé : bois, or et lettres en relief. Les Canvas habituels restent en place, ils gardent
/// la mise en page, les clics et les textes. À l'ouverture de la scène, chaque image connue reçoit son modèle 3D
/// (Image3D) et chaque texte ses lettres (Texte3D) ; la version plate devient transparente.
/// Ce composant n'est que dans les scènes ToonScapes : ailleurs, l'interface reste plate.
/// </summary>
[DefaultExecutionOrder(-100)]
public class Interface3D : MonoBehaviour
{
    [Serializable]
    public struct Modele
    {
        [Tooltip("Image plate à remplacer.")]
        public Texture image;
        public Mesh maillage;
        public Material matiere;
        [Tooltip("Largeur / hauteur de l'image.")]
        public float proportions;
        [Tooltip("Hauteur de la face où se posent les textes et les boutons (part de la largeur).")]
        public float surface;
    }

    public Modele[] modeles;
    [Tooltip("Une lettre par maillage, nommés d'après leur code : car_0041 pour A.")]
    public Mesh[] lettres;
    public Material matiereLettres;

    /// <summary>Décollement des images et textes restés plats, pour ne pas se confondre avec le bois.</summary>
    const float Jeu = 4f;

    static Interface3D active;
    readonly Dictionary<char, Texte3D.Lettre> alphabet = new Dictionary<char, Texte3D.Lettre>();
    readonly Dictionary<Transform, float> avances = new Dictionary<Transform, float>();

    void Awake()
    {
        active = this;
        foreach (var m in lettres) alphabet[(char)Convert.ToInt32(m.name.Substring(4), 16)] = new Texte3D.Lettre(m);
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Habiller(c);
        foreach (var t in FindObjectsByType<TextMeshPro>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Habiller(t);
    }

    /// <summary>Lettres en 3D pour un texte créé en cours de partie. Sans effet dans le décor low poly.</summary>
    public static void Habiller(TMP_Text texte)
    {
        if (active != null) texte.gameObject.AddComponent<Texte3D>().Preparer(texte, active.alphabet, active.matiereLettres);
    }

    /// <summary>Dans un Canvas, une image recouvre celles dessinées avant elle. En 3D, elle se pose sur leur face avant.</summary>
    void Habiller(Canvas canvas)
    {
        var supports = new List<Image3D>();
        foreach (var g in canvas.GetComponentsInChildren<Graphic>(true))
        {
            float hauteur = 0f;
            foreach (var s in supports)                                          // un panneau fermé ne se pose pas sur la page affichée
                if (s.gameObject.activeInHierarchy == g.gameObject.activeInHierarchy && s.Porte(g.rectTransform)) hauteur = s.Dessus;

            int i = Array.FindIndex(modeles, m => m.image == g.mainTexture);
            bool peint = g.GetComponentInParent<RectMask2D>(true) != null;        // liste qui défile : elle reste peinte sur le bois
            if (i >= 0)
            {
                var image = g.gameObject.AddComponent<Image3D>();
                image.Preparer(g, modeles[i], hauteur);
                supports.Add(image);
                hauteur = image.Dessus;
            }
            else if (g is TMP_Text t && !peint) Habiller(t);
            else if (hauteur > 0f) hauteur += Jeu;
            Avancer(g.transform, hauteur);
        }
    }

    /// <summary>Avance un élément vers le joueur (-z), en tenant compte de ce que ses parents ont déjà avancé.</summary>
    void Avancer(Transform t, float hauteur)
    {
        float deja = 0f;
        for (var p = t.parent; p != null; p = p.parent)
            if (avances.TryGetValue(p, out deja)) break;
        t.localPosition += Vector3.back * (hauteur - deja);
        avances[t] = hauteur;
    }
}
