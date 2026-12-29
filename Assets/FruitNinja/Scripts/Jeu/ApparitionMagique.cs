using System.Collections;
using UnityEngine;

/// <summary>
/// Apparition du fruit START : le son monte, puis un halo blanc qui s'éteint, une gerbe
/// d'étincelles et le « pop » élastique du fruit, avec une petite vibration des manettes.
/// Le fruit ne peut pas être coupé avant la fin de l'apparition.
/// </summary>
public class ApparitionMagique : MonoBehaviour
{
    [Header("Son (3D, au point d'apparition)")]
    public AudioClip son;
    [Range(0f, 1f)] public float volume = 0.9f;
    [Tooltip("Attente avant que le fruit apparaisse : la montée du son dure aussi longtemps (s).")]
    public float attente = 0.65f;

    [Header("Visuel")]
    public Material materiauEclat;
    public Material materiauEtincelle;
    [Tooltip("Teinte des étincelles (l'intensité lumineuse, pour le bloom, vient du matériau).")]
    public Color couleur = new Color(0.25f, 0.85f, 1f, 1f);

    private Vector3 echelle;
    private Collider[] colliders;
    private Transform racineFx;

    private void Start()
    {
        echelle = transform.localScale;
        colliders = GetComponentsInChildren<Collider>();
        foreach (var c in colliders) c.enabled = false;
        transform.localScale = Vector3.zero;
        StartCoroutine(Jouer());
    }

    private IEnumerator Jouer()
    {
        Vector3 centre = transform.position;
        SonSpatial.Jouer(son, centre, volume, 0f);

        // Les effets vivent à côté du fruit (pas en enfant) pour ne pas suivre son échelle
        racineFx = new GameObject("FX_Apparition_Start").transform;
        racineFx.position = centre;

        yield return new WaitForSeconds(attente);

        // Impact : halo, étincelles, pop du fruit, vibration
        StartCoroutine(Eclat(centre));
        Etincelles(centre);
        Vibrations.Envoyer(0.45f, 0.12f);
        foreach (var c in colliders) if (c != null) c.enabled = true;

        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f)
        {
            // Élastique : dépasse puis revient (pop cartoon)
            float s = 1f + Mathf.Sin(t * Mathf.PI * 2.5f) * Mathf.Exp(-t * 4f) * 0.35f;
            transform.localScale = echelle * Mathf.Min(1f, t * 4f) * s;
            yield return null;
        }
        transform.localScale = echelle;
        Destroy(racineFx.gameObject, 1.2f);
    }

    private IEnumerator Eclat(Vector3 centre)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(q.GetComponent<Collider>());
        q.name = "Eclat";
        q.transform.SetParent(racineFx, false);
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = materiauEclat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var bloc = new MaterialPropertyBlock();
        Color plein = materiauEclat.GetColor("_Tint");
        var cam = Camera.main;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.3f)
        {
            if (cam != null) q.transform.rotation = Quaternion.LookRotation(q.transform.position - cam.transform.position);
            q.transform.localScale = Vector3.one * Mathf.Lerp(0.3f, 1.8f, Mathf.Sqrt(t));
            bloc.SetColor("_Tint", plein * (1f - t));                     // s'éteint pendant qu'il grandit
            r.SetPropertyBlock(bloc);
            yield return null;
        }
        Destroy(q);
    }

    private void Etincelles(Vector3 centre)
    {
        var go = new GameObject("Etincelles");
        go.transform.SetParent(racineFx, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.5f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
        main.startColor = new ParticleSystem.MinMaxGradient(couleur, Color.white);
        main.gravityModifier = 0.35f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 64;
        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(PlatformFx.IsQuest ? 24 : 48)) });
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.05f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = materiauEtincelle;
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.velocityScale = 0.04f;
        pr.lengthScale = 1.5f;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
    }

    private void OnDestroy()
    {
        if (racineFx != null) Destroy(racineFx.gameObject);
    }
}
