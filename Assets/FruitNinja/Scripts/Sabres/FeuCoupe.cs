using UnityEngine;

/// <summary>
/// Grande flamme rouge au milieu de la face de coupe d'un morceau. Un seul rectangle, tourné vers le joueur et
/// toujours droit : le shader FruitNinja/FeuCoupe y dessine la flamme, qui monte vers le haut du monde.
/// </summary>
public class FeuCoupe : MonoBehaviour
{
    static readonly int IdForce = Shader.PropertyToID("_Force"), IdGraine = Shader.PropertyToID("_Graine"), IdRayon = Shader.PropertyToID("_Rayon");
    static Mesh rectangle;

    MeshRenderer rendu;
    MaterialPropertyBlock bloc;
    float force, duree, age, graine, rayon;

    public static FeuCoupe Creer(Transform morceau, Material mat)
    {
        if (rectangle == null)
        {
            // Les sommets sont placés par le shader, à partir des uv
            rectangle = new Mesh
            {
                name = "Flamme",
                vertices = new Vector3[4],
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one },
                triangles = new[] { 0, 2, 1, 1, 2, 3 }
            };
        }
        var go = new GameObject("Feu");
        go.transform.SetParent(morceau, false);
        go.AddComponent<MeshFilter>().sharedMesh = rectangle;
        var rendu = go.AddComponent<MeshRenderer>();
        rendu.sharedMaterial = mat;
        rendu.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rendu.receiveShadows = false;
        var f = go.AddComponent<FeuCoupe>();
        f.rendu = rendu;
        f.bloc = new MaterialPropertyBlock();
        go.SetActive(false);
        return f;
    }

    public void Allumer(FaceCoupe face, float force, float duree)
    {
        this.force = force;
        this.duree = duree;
        age = 0f;
        graine = Random.value * 50f;
        transform.localPosition = face.centre;
        rayon = Mathf.Sqrt(face.largeurU * face.largeurW) * transform.lossyScale.x;
        gameObject.SetActive(true);
        Appliquer();
    }

    public void Eteindre() => gameObject.SetActive(false);

    void Update()
    {
        age += Time.deltaTime;
        if (age >= duree) { gameObject.SetActive(false); return; }
        Appliquer();
    }

    void Appliquer()
    {
        float t = age / duree;
        bloc.SetFloat(IdForce, force * Mathf.Clamp01(age / 0.08f + 0.3f) * (1f - t * t));
        bloc.SetFloat(IdGraine, graine);
        bloc.SetFloat(IdRayon, rayon);
        rendu.SetPropertyBlock(bloc);
        rendu.bounds = new Bounds(transform.position + Vector3.up * rayon, Vector3.one * (rayon * 5f));
    }
}
