using UnityEngine;

/// <summary>
/// Physique approchée du contact lame / objet libre. Calcul pur (aucun objet Unity modifié), donc testable.
///
/// 1. La vitesse relative est séparée en trois : dans le sens du tranchant, vers le plat, le long de la lame.
/// 2. Dos ou plat en avant : rebond.
/// 3. Tranchant en avant : l'énergie disponible est ½·µ·v², avec µ = m·M/(m+M) la masse réduite : un objet
///    léger et libre recule au lieu de se laisser couper. Le travail à fournir est énergie/m² × section,
///    réduit quand la lame glisse en même temps (trancher demande moins de force que presser).
/// 4. entame = énergie / travail : ≥ 1 coupé ; entre entameMin et 1, la lame reste prise ; en dessous, rebond.
/// </summary>
public static class PhysiqueCoupe
{
    public enum Issue { Rien, Rebond, Coince, Coupe }

    public struct Resultat
    {
        public Issue issue;
        /// <summary>Part de l'objet traversée par la lame (0 à 1).</summary>
        public float entame;
        /// <summary>Vitesse dans le sens du tranchant (m/s ; négative = dos).</summary>
        public float vTranchant;
        /// <summary>Angle entre le geste et le tranchant (degrés).</summary>
        public float angle;
    }

    /// <param name="vLame">Vitesse de la lame au point de contact.</param>
    /// <param name="vObjet">Vitesse de l'objet.</param>
    /// <param name="vitesseMin">Vitesse propre de la lame sous laquelle rien n'est coupé en entier.</param>
    public static Resultat Decider(ReglagesSabre r, ReglagesSabre.Matiere m, Vector3 axe, Vector3 tranchant,
                                   Vector3 vLame, Vector3 vObjet, float vitesseMin)
    {
        Vector3 v = vLame - vObjet;
        float vAxe = Vector3.Dot(v, axe);
        Vector3 travers = v - axe * vAxe;
        var res = new Resultat { vTranchant = Vector3.Dot(travers, tranchant), angle = Vector3.Angle(travers, tranchant) };
        if (travers.sqrMagnitude < 0.01f) return res;                       // contact sans vitesse : rien

        res.issue = Issue.Rebond;
        if (res.angle > r.angleMax || res.vTranchant < vitesseMin) return res;

        float mu = m.masse * r.masseLame / (m.masse + r.masseLame);
        res.entame = 0.5f * mu * res.vTranchant * res.vTranchant / (m.Travail * Glissement(vAxe, res.vTranchant));
        if (res.entame < r.entameMin) return res;
        // Sabre presque immobile et objet qui tombe dessus : il s'y plante, mais ne se coupe pas tout seul
        res.issue = res.entame >= 1f && vLame.magnitude >= vitesseMin ? Issue.Coupe : Issue.Coince;
        res.entame = Mathf.Min(res.entame, res.issue == Issue.Coupe ? 1f : 0.9f);
        return res;
    }

    /// <summary>Réduction de l'effort quand la lame glisse le long de son tranchant (limitée par le frottement).</summary>
    public static float Glissement(float vAxe, float vTranchant)
    {
        float xi = vAxe / Mathf.Max(0.1f, vTranchant);
        return Mathf.Max(0.5f, 1f / (1f + xi * xi));
    }

    /// <summary>Vitesse nécessaire pour couper net, tranchant bien aligné et sans glissement (m/s).</summary>
    public static float VitesseDeCoupe(ReglagesSabre r, ReglagesSabre.Matiere m)
    {
        float mu = m.masse * r.masseLame / (m.masse + r.masseLame);
        return Mathf.Sqrt(2f * m.Travail / mu);
    }

    /// <summary>
    /// Vitesse de l'objet repoussé par la lame. Une lame tenue à la main ne catapulte pas un fruit mou : elle le
    /// pousse. Il repart à peu près à la vitesse de la lame ; les coups forts s'amortissent (chair écrasée, poignet
    /// qui cède) et un objet lourd part moins vite. Le frottement l'entraîne un peu le long de la lame.
    /// </summary>
    /// <param name="versObjet">Direction de la lame vers le centre de l'objet, perpendiculaire à la lame.</param>
    public static Vector3 Rebondir(ReglagesSabre r, ReglagesSabre.Matiere m, Vector3 versObjet, Vector3 vLame, Vector3 vObjet)
    {
        float pousse = Vector3.Dot(vLame, versObjet), avant = Vector3.Dot(vObjet, versObjet);
        if (pousse - avant <= 0f) return vObjet;
        float amorti = pousse <= 3f ? pousse : 3f + (pousse - 3f) * 0.5f;
        float lourd = Mathf.Clamp(1.38f / (1.2f + m.masse), 0.6f, 1f);
        float apres = Mathf.Max(avant, amorti * lourd) + m.rebond * 0.15f * (pousse - avant);
        Vector3 glisse = Vector3.ProjectOnPlane(vLame - vObjet, versObjet);
        return vObjet + versObjet * (apres - avant) + glisse * 0.15f;
    }

    /// <summary>Force nécessaire pour avancer dans un objet déjà entamé (N) : énergie/m² × largeur en contact.</summary>
    public static float ForceDeCoupe(ReglagesSabre.Matiere m, float entame)
    {
        float e = Mathf.Clamp(entame, 0.02f, 0.98f), ra = m.Rayon;
        return m.energie * 2f * ra * Mathf.Sqrt(1f - (1f - 2f * e) * (1f - 2f * e));
    }

    /// <summary>
    /// Objet pris sur la lame, vu depuis la lame : il subit la pesanteur moins l'accélération de la lame.
    /// Poussé vers le tranchant, il s'enfonce si la force dépasse la résistance ; tiré dehors ou vers la
    /// pointe plus fort que le serrage, il se détache. Renvoie vrai s'il se détache.
    /// </summary>
    public static bool AvancerPrise(ReglagesSabre.Matiere m, Vector3 axe, Vector3 tranchant, Vector3 accLame, float dt,
                                    ref float entame, ref float vitesse)
    {
        Vector3 a = Physics.gravity - accLame;
        Vector3 cote = Vector3.Cross(axe, tranchant);
        float dehors = Vector3.Dot(a, tranchant);                          // > 0 : s'éloigne du tranchant
        float resistance = ForceDeCoupe(m, entame) / m.masse;               // en accélération (m/s²)

        float pousse = -dehors - resistance;
        vitesse = Mathf.Max(0f, vitesse + pousse * dt);
        entame += vitesse * dt / (2f * m.Rayon);

        // Serrage pris égal à la résistance ; sur les côtés, la chair tient des deux côtés de la lame
        float dA = Vector3.Dot(a, axe), dC = Vector3.Dot(a, cote) / 3f, dE = Mathf.Max(0f, dehors);
        return Mathf.Sqrt(dA * dA + dC * dC + dE * dE) > resistance && dehors > -resistance;
    }
}
