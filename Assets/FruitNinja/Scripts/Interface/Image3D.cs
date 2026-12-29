using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Modèle 3D d'une image de l'interface. L'image plate est transparente mais reçoit toujours les clics ; le modèle suit
/// sa teinte (survol, appui), son enfoncement et, pour une jauge, sa part remplie.
/// </summary>
public class Image3D : MonoBehaviour
{
    static readonly int IdTeinte = Shader.PropertyToID("_Teinte"), IdRempli = Shader.PropertyToID("_Rempli");

    Graphic plate;
    Image jauge;
    MeshRenderer rendu;
    MaterialPropertyBlock bloc;
    float repos, course;
    Color teinte = Color.clear;
    float rempli = -1f;

    /// <summary>Hauteur de sa face avant, mesurée depuis le Canvas.</summary>
    public float Dessus { get; private set; }

    public void Preparer(Graphic image, Interface3D.Modele modele, float hauteur)
    {
        plate = image;
        jauge = image as Image;
        if (jauge != null && jauge.type != Image.Type.Filled) jauge = null;

        // Le modèle fait 1 de large : il prend la taille de l'image, et garde ses proportions si l'image les garde
        Rect r = image.rectTransform.rect;
        Vector2 taille = r.size;
        if (image is Image s && s.preserveAspect)
            taille = taille.x > taille.y * modele.proportions ? new Vector2(taille.y * modele.proportions, taille.y) : new Vector2(taille.x, taille.x / modele.proportions);
        var echelle = new Vector3(taille.x, taille.y * modele.proportions, 0f);
        echelle.z = Mathf.Min(echelle.x, echelle.y);
        float epaisseur = modele.surface * echelle.z;
        Dessus = hauteur + epaisseur;

        var go = new GameObject("Modele_3D") { layer = gameObject.layer };
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(r.center.x, r.center.y, epaisseur);      // l'image, qui reçoit les clics, est sur la face avant
        go.transform.localScale = echelle;
        go.AddComponent<MeshFilter>().sharedMesh = modele.maillage;
        rendu = go.AddComponent<MeshRenderer>();
        rendu.sharedMaterial = modele.matiere;
        rendu.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        bloc = new MaterialPropertyBlock();

        course = TryGetComponent(out Button _) ? epaisseur * 0.5f : 0f;
        Color c = image.color;
        c.a = 0f;
        image.color = c;
        image.canvasRenderer.cullTransparentMesh = true;
    }

    /// <summary>Vrai si le milieu de l'autre élément est dans cette image.</summary>
    public bool Porte(RectTransform autre)
    {
        Vector3 p = transform.InverseTransformPoint(autre.TransformPoint(autre.rect.center));
        return plate.rectTransform.rect.Contains(p);
    }

    void Start() => repos = transform.localPosition.z;

    void LateUpdate()
    {
        Color t = plate.canvasRenderer.GetColor();              // réglée par le composant Button : survol, appui
        float r = jauge != null ? jauge.fillAmount : 1f;
        if (t == teinte && r == rempli) return;
        teinte = t;
        rempli = r;
        bloc.SetColor(IdTeinte, t);
        bloc.SetFloat(IdRempli, r);
        rendu.SetPropertyBlock(bloc);
        if (course > 0f)
        {
            Vector3 p = transform.localPosition;
            p.z = repos + course * Mathf.InverseLerp(0.9f, 0.75f, t.r);          // appuyé, le bouton s'enfonce
            transform.localPosition = p;
        }
    }
}
