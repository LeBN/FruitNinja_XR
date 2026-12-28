using EzySlice;
using UnityEngine;

/// <summary>
/// Fruit coupé en partie seulement. Le fruit est tranché pour de vrai dans le plan de la lame, mais ses deux
/// moitiés restent en place et s'écartent un peu, comme un livre entrouvert : la charnière est le tranchant.
/// On voit donc la chair, lumineuse, uniquement là où la lame est déjà passée.
/// </summary>
public class Entaille : MonoBehaviour
{
    const float Ouverture = 6f;                 // écart de chaque moitié (degrés)
    static readonly int IdCouleur = Shader.PropertyToID("_BaseColor"), IdEmission = Shader.PropertyToID("_EmissionColor");

    readonly Transform[] moities = new Transform[2];
    readonly MeshFilter[] filtres = new MeshFilter[2];
    readonly MeshRenderer[] rendus = new MeshRenderer[2];
    Renderer entier;
    MaterialPropertyBlock bloc;
    Vector3 axeLocal, entreeLocale, sortieLocale;

    /// <summary>Points d'entrée et de sortie de la lame dans le fruit, le long du tranchant (monde).</summary>
    public Vector3 Entree => transform.TransformPoint(entreeLocale);
    public Vector3 Sortie => transform.TransformPoint(sortieLocale);
    public bool Ouverte { get; private set; }

    /// <summary>Faux si la lame passe à côté du modèle (la zone de contact est plus large que lui).</summary>
    public bool Ouvrir(Vector3 surLame, Vector3 axe, Vector3 tranchant, Material face, Color interieur)
    {
        Fermer();
        Vector3 normale = Vector3.Cross(axe, tranchant).normalized;
        SlicedHull coupe = gameObject.Slice(surLame, normale, face);
        if (coupe == null || coupe.upperHull == null || coupe.lowerHull == null || !FaceCoupe.Lire(coupe.upperHull))
        {
            if (coupe != null && coupe.upperHull != null) Destroy(coupe.upperHull);
            if (coupe != null && coupe.lowerHull != null) Destroy(coupe.lowerHull);
            return false;
        }

        float t0 = float.MaxValue, t1 = float.MinValue;
        foreach (int i in FaceCoupe.indices)
        {
            float t = Vector3.Dot(transform.TransformPoint(FaceCoupe.sommets[i]) - surLame, tranchant);
            t0 = Mathf.Min(t0, t);
            t1 = Mathf.Max(t1, t);
        }
        entreeLocale = transform.InverseTransformPoint(surLame + tranchant * t0);
        sortieLocale = transform.InverseTransformPoint(surLame + tranchant * t1);
        axeLocal = transform.InverseTransformDirection(axe);

        if (moities[0] == null) Creer();
        entier = GetComponent<Renderer>();
        int sous = coupe.upperHull.subMeshCount;
        var mats = TryGetComponent(out ObjetLance l) ? l.MateriauxCoupe(face, sous) : entier.sharedMaterials;
        bloc ??= new MaterialPropertyBlock();
        Color lumineux = Color.Lerp(interieur, Color.white, 0.35f);        // se détache de la peau, même de la même couleur
        bloc.SetColor(IdCouleur, lumineux);
        bloc.SetColor(IdEmission, lumineux * 1.1f);
        for (int k = 0; k < 2; k++)
        {
            filtres[k].sharedMesh = k == 0 ? coupe.upperHull : coupe.lowerHull;
            rendus[k].sharedMaterials = mats;
            rendus[k].SetPropertyBlock(bloc, filtres[k].sharedMesh.subMeshCount - 1);
            moities[k].gameObject.SetActive(true);
        }
        entier.enabled = false;
        Ouverte = true;
        return true;
    }

    /// <summary>Place la charnière à la profondeur atteinte (0 : entrée, 1 : sortie).</summary>
    public void Avancer(float entame)
    {
        if (!Ouverte) return;
        Vector3 charniere = Vector3.Lerp(entreeLocale, sortieLocale, entame);
        for (int k = 0; k < 2; k++)
        {
            Quaternion r = Quaternion.AngleAxis(k == 0 ? -Ouverture : Ouverture, axeLocal);
            moities[k].SetLocalPositionAndRotation(charniere - r * charniere, r);
        }
    }

    /// <summary>Le fruit redevient entier (retour à la réserve).</summary>
    public void Fermer()
    {
        if (!Ouverte) return;
        Ouverte = false;
        for (int k = 0; k < 2; k++)
        {
            Destroy(filtres[k].sharedMesh);
            filtres[k].sharedMesh = null;
            moities[k].gameObject.SetActive(false);
        }
        entier.enabled = true;
    }

    void Creer()
    {
        for (int k = 0; k < 2; k++)
        {
            var go = new GameObject("Moitie_" + k) { layer = gameObject.layer };
            moities[k] = go.transform;
            moities[k].SetParent(transform, false);
            filtres[k] = go.AddComponent<MeshFilter>();
            rendus[k] = go.AddComponent<MeshRenderer>();
        }
    }

    void OnDestroy()
    {
        foreach (var f in filtres) if (f != null && f.sharedMesh != null) Destroy(f.sharedMesh);
    }
}
