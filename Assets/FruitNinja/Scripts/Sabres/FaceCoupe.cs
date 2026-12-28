using System.Collections.Generic;
using UnityEngine;

/// <summary>Géométrie d'un morceau coupé, lue sur sa face de coupe (dernier sous-maillage créé par EzySlice).</summary>
public struct FaceCoupe
{
    /// <summary>Milieu de la face (repère du maillage).</summary>
    public Vector3 centre;
    /// <summary>Perpendiculaire à la face, vers l'intérieur du morceau.</summary>
    public Vector3 dedans;
    /// <summary>Deux directions de la face, et l'étendue du morceau (demi-largeurs, hauteur).</summary>
    public Vector3 u, w;
    public float largeurU, largeurW, hauteur;

    public static readonly List<Vector3> sommets = new List<Vector3>();
    public static readonly List<int> indices = new List<int>();

    /// <summary>Remplit « sommets » et « indices » avec la face. Faux si le maillage n'a pas de face de coupe.</summary>
    public static bool Lire(Mesh m)
    {
        if (m == null || m.subMeshCount < 2) return false;
        m.GetVertices(sommets);
        m.GetTriangles(indices, m.subMeshCount - 1);
        return indices.Count >= 3;
    }

    public static bool Mesurer(Mesh m, out FaceCoupe f)
    {
        f = default;
        if (!Lire(m)) return false;
        Vector3 n = Vector3.zero;
        for (int i = 0; i + 2 < indices.Count; i += 3)
        {
            Vector3 a = sommets[indices[i]], t = Vector3.Cross(sommets[indices[i + 1]] - a, sommets[indices[i + 2]] - a);
            n += Vector3.Dot(t, n) < 0f ? -t : t;
        }
        if (n.sqrMagnitude < 1e-20f) return false;
        n /= n.magnitude;
        Vector3 surFace = sommets[indices[0]];
        if (Vector3.Dot(m.bounds.center - surFace, n) < 0f) n = -n;
        f.dedans = n;
        f.u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        f.w = Vector3.Cross(f.u, n);

        float u0 = float.MaxValue, u1 = float.MinValue, w0 = float.MaxValue, w1 = float.MinValue;
        foreach (var s in sommets)
        {
            Vector3 d = s - surFace;
            float du = Vector3.Dot(d, f.u), dw = Vector3.Dot(d, f.w);
            u0 = Mathf.Min(u0, du); u1 = Mathf.Max(u1, du);
            w0 = Mathf.Min(w0, dw); w1 = Mathf.Max(w1, dw);
            f.hauteur = Mathf.Max(f.hauteur, Vector3.Dot(d, n));
        }
        f.largeurU = (u1 - u0) / 2f;
        f.largeurW = (w1 - w0) / 2f;
        f.centre = surFace + f.u * ((u0 + u1) / 2f) + f.w * ((w0 + w1) / 2f);
        return true;
    }
}
