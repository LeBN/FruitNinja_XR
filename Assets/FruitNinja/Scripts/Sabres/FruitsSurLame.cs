using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fruits entamés mais pas tranchés : ils restent pris sur la lame, sans compter de point. Selon les
/// accélérations de la lame (PhysiqueCoupe.AvancerPrise), ils finissent coupés, sont lancés, ou restent là.
/// </summary>
[RequireComponent(typeof(SwordSlicer))]
[DefaultExecutionOrder(-20)]
public class FruitsSurLame : MonoBehaviour
{
    class Prise
    {
        public ObjetLance objet;
        public int lancer;
        public Rigidbody corps;
        public ReglagesSabre.Matiere matiere;
        public Entaille entaille;
        public float place, entame, vitesse, age;
        public Vector3 ecart;            // du centre de la lame au centre du fruit, repère du sabre
        public Quaternion rotation;      // repère du sabre
        public Vector3 vLisse, aLisse;
    }

    const int Max = 3;
    readonly List<Prise> prises = new List<Prise>(Max);
    SwordSlicer sabre;
    GesteLame geste;

    public bool Contient(ObjetLance o)
    {
        foreach (var p in prises) if (p.objet == o && o.NumeroLancer == p.lancer) return true;
        return false;
    }
    public int Nombre => prises.Count;
    public float Entame(ObjetLance o) { foreach (var p in prises) if (p.objet == o) return p.entame; return 0f; }

    void Awake() => sabre = GetComponent<SwordSlicer>();

    /// <summary>Faux si la lame est pleine, ou si elle passe à côté du modèle.</summary>
    public bool Prendre(ObjetLance o, GesteLame g, Vector3 contact, float entame, ReglagesSabre.Matiere m)
    {
        if (prises.Count >= Max || !o.TryGetComponent(out Rigidbody rb)) return false;
        geste = g;
        float place = g.Place(contact);
        Vector3 surLame = Vector3.Lerp(g.Debut.position, g.Fin.position, place);
        if (!o.TryGetComponent(out Entaille entaille)) entaille = o.gameObject.AddComponent<Entaille>();
        if (!entaille.Ouvrir(surLame, g.Axe, g.Tranchant, sabre.crossSectionMaterial, SwordSlicer.FruitColor(o.gameObject) ?? Color.red)) return false;
        entaille.Avancer(entame);
        var p = new Prise
        {
            objet = o, lancer = o.NumeroLancer, corps = rb, matiere = m, place = place, entame = entame,
            entaille = entaille,
            ecart = Quaternion.Inverse(transform.rotation) * (Centre(o) - surLame),
            rotation = Quaternion.Inverse(transform.rotation) * o.transform.rotation,
            vLisse = g.Vitesse(place),
        };
        o.Coince = true;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;
        prises.Add(p);
        return true;
    }

    static Vector3 Centre(ObjetLance o) => o.TryGetComponent(out Collider c) ? c.bounds.center : o.transform.position;

    void Update()
    {
        for (int i = prises.Count - 1; i >= 0; i--)
        {
            var p = prises[i];
            // Rendu à la réserve (bombe, fin de partie) ou coupé par l'autre sabre
            if (p.objet == null || !p.objet.Coince || p.objet.NumeroLancer != p.lancer) { prises.RemoveAt(i); continue; }
            if (!geste.Valide) continue;

            float dt = Time.deltaTime;
            Vector3 v = Vector3.Lerp(p.vLisse, geste.Vitesse(p.place), 1f - Mathf.Exp(-dt / 0.02f));
            p.aLisse = Vector3.Lerp(p.aLisse, (v - p.vLisse) / dt, 1f - Mathf.Exp(-dt / 0.015f));
            p.vLisse = v;
            p.age += dt;
            if (p.age < 0.06f) continue;                                      // le choc lui-même est déjà compté

            Vector3 axe = geste.Axe, tranchant = geste.Tranchant;
            bool lache = PhysiqueCoupe.AvancerPrise(p.matiere, axe, tranchant, p.aLisse, dt, ref p.entame, ref p.vitesse);
            if (p.entame >= 1f)
            {
                prises.RemoveAt(i);
                Liberer(p, geste.Vitesse(p.place), RotationLame());
                sabre.FinirCoupe(p.objet.gameObject, Vector3.Lerp(geste.Debut.position, geste.Fin.position, p.place), geste.Vitesse(p.place).magnitude);
            }
            else if (lache)
            {
                prises.RemoveAt(i);
                Liberer(p, Vector3.ClampMagnitude(p.vLisse, 14f), RotationLame());
                sabre.Ignorer(p.objet.gameObject, 0.25f);
            }
        }
    }

    void LateUpdate()
    {
        foreach (var p in prises)
        {
            // Le tranchant (à demiLargeur du milieu de la lame) doit être au fond de l'entaille, dans le modèle visible
            if (p.objet == null) continue;
            p.entaille.Avancer(p.entame);
            Vector3 surLame = Vector3.Lerp(geste.Debut.position, geste.Fin.position, p.place), tranchant = geste.Tranchant;
            Vector3 fond = Vector3.Lerp(p.entaille.Entree, p.entaille.Sortie, p.entame);
            float manque = ReglagesSabre.Actifs.demiLargeur - Vector3.Dot(fond - surLame, tranchant);
            p.ecart += Quaternion.Inverse(transform.rotation) * tranchant * (manque * (1f - Mathf.Exp(-Time.deltaTime / 0.02f)));
        }
        Poser();
    }

    // Aussi appelé juste avant le rendu, après la dernière lecture des manettes : le fruit ne traîne pas derrière la lame
    [BeforeRenderOrder(1000)]
    void Poser()
    {
        foreach (var p in prises)
        {
            if (p.objet == null || !p.objet.Coince) continue;
            Vector3 surLame = Vector3.Lerp(geste.Debut.position, geste.Fin.position, p.place);
            Quaternion rot = transform.rotation * p.rotation;
            Vector3 centreLocal = p.objet.TryGetComponent(out SphereCollider s) ? Vector3.Scale(s.center, p.objet.transform.lossyScale) : Vector3.zero;
            p.objet.transform.SetPositionAndRotation(surLame + transform.rotation * p.ecart - rot * centreLocal, rot);
        }
    }

    // Le fruit tournait avec la lame : il part avec cette rotation, limitée pour que le geste reste lisible
    Vector3 RotationLame()
    {
        Vector3 lame = geste.Fin.position - geste.Debut.position;
        return Vector3.ClampMagnitude(Vector3.Cross(lame, geste.VitesseFin - geste.VitesseDebut) / Mathf.Max(lame.sqrMagnitude, 1e-4f), 4f);
    }

    static void Liberer(Prise p, Vector3 vitesse, Vector3 rotation)
    {
        p.objet.Relancer();
        p.corps.isKinematic = false;
        p.corps.linearVelocity = vitesse;
        p.corps.angularVelocity = rotation;
    }

    /// <summary>Retire un objet de la lame sans le lancer (coupé par l'autre sabre).</summary>
    public void Oublier(ObjetLance o) => prises.RemoveAll(p => p.objet == o);

    void OnEnable() => Application.onBeforeRender += Poser;

    void OnDisable()
    {
        Application.onBeforeRender -= Poser;
        // Manette éteinte : les fruits retombent
        foreach (var p in prises) if (p.objet != null && p.objet.Coince) Liberer(p, Vector3.zero, Vector3.zero);
        prises.Clear();
    }
}
