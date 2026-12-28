using TMPro;
using UnityEngine;

/// <summary>Bouton « Effet pellicule : Oui / Non » du menu Paramètres. Le changement est immédiat.</summary>
public class ReglagePellicule : MonoBehaviour
{
    public TMP_Text texte;

    private void OnEnable() => Afficher();

    /// <summary>Appelé par le bouton.</summary>
    public void Basculer()
    {
        Parametres.EffetPellicule = !Parametres.EffetPellicule;
        Afficher();
    }

    private void Afficher()
    {
        if (texte != null) texte.text = Parametres.EffetPellicule ? "Oui" : "Non";
    }
}
