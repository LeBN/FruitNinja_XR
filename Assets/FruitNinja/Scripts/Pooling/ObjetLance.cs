using UnityEngine;

/// <summary>
/// Données de jeu d'un objet lancé (fruit, pomme d'or, bombe), remises à zéro à chaque réutilisation :
/// type, valeur, état (en vol, coupé, explosé, sorti), durée de vie.
/// <see cref="Resoudre"/> garantit qu'un objet n'est compté qu'une fois, même touché par les deux
/// sabres au même instant. L'objet retourne seul dans sa réserve à la fin de sa durée de vie ou
/// s'il sort de la zone de jeu.
/// </summary>
public class ObjetLance : MonoBehaviour, IReinitialisable
{
    public enum Type { Fruit, Bonus, Bombe }
    public enum Etat { EnVol, Coupe, Explose, Sorti }

    public Type type = Type.Fruit;
    [Tooltip("Points gagnés quand un sabre coupe cet objet. Sans effet sur une bombe : sa pénalité est bombPenalty, sur les sabres.")]
    public int valeur = 1;
    [Tooltip("Durée de vie après le lancer (s), comme en Part 1.")]
    public float dureeVie = 1.5f;
    [Tooltip("Retour à la réserve si l'objet tombe plus bas que son point de départ moins cette marge (m).")]
    public float margeSortie = 3f;

    public Etat EtatActuel { get; private set; }
    public bool Resolu => EtatActuel != Etat.EnVol;

    /// <summary>Numéro unique du lancer : une instance réutilisée en change à chaque sortie de réserve.</summary>
    public int NumeroLancer { get; private set; }
    static int compteurLancers;

    /// <summary>Entamé et pris sur une lame : ni compté, ni soumis à la durée de vie.</summary>
    public bool Coince { get; set; }

    float minuteur;
    float altitudeDepart;
    bool gereParReserve;
    Material[] materiauxOrigine, materiauxCoupe;

    void Awake() => PeauxFruits.Habiller(gameObject);

    public void OnPrendre()
    {
        EtatActuel = Etat.EnVol;
        NumeroLancer = ++compteurLancers;
        minuteur = dureeVie;
        altitudeDepart = transform.position.y;
        gereParReserve = true;
        Coince = false;
    }

    public void OnRendre()
    {
        gereParReserve = false;
        Coince = false;
        if (TryGetComponent(out Entaille e)) e.Fermer();
    }

    /// <summary>Repart en vol depuis une lame, avec une durée de vie complète.</summary>
    public void Relancer()
    {
        Coince = false;
        minuteur = dureeVie;
        altitudeDepart = transform.position.y;
    }

    /// <summary>
    /// Marque l'objet comme résolu. Renvoie false s'il l'était déjà : le second sabre ne recompte rien.
    /// </summary>
    public bool Resoudre(Etat etat)
    {
        if (Resolu) return false;
        EtatActuel = etat;
        return true;
    }

    void Update()
    {
        // Objet posé hors réserve (socle de la galerie de debug) : pas de durée de vie
        if (Resolu || Coince || !gereParReserve) return;
        minuteur -= Time.deltaTime;
        if (minuteur <= 0f || transform.position.y < altitudeDepart - margeSortie)
        {
            EtatActuel = Etat.Sorti;
            ReserveObjets.Rendre(gameObject);
        }
    }

    /// <summary>Matériaux des morceaux (ceux du fruit + la face de coupe), calculés une seule fois.</summary>
    public Material[] MateriauxCoupe(Material faceCoupe, int sousMaillages)
    {
        materiauxOrigine ??= GetComponent<Renderer>().sharedMaterials;
        if (sousMaillages <= materiauxOrigine.Length) return materiauxOrigine;   // coupe rasante : EzySlice n'a pas fait de face
        if (materiauxCoupe == null)
        {
            materiauxCoupe = new Material[materiauxOrigine.Length + 1];
            System.Array.Copy(materiauxOrigine, materiauxCoupe, materiauxOrigine.Length);
            materiauxCoupe[materiauxOrigine.Length] = faceCoupe;
        }
        return materiauxCoupe;
    }
}
