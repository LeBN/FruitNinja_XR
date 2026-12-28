using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Place le joueur au point de départ de la scène, tourné vers les menus. Le casque donne sa position par
/// rapport au centre de la zone de jeu de la pièce : un joueur qui en est loin apparaissait loin des menus.
/// Le rig est donc décalé pour que la TÊTE soit au point de départ, dès que le casque est porté et suivi,
/// puis à chaque recentrage demandé au casque (appui long sur le bouton Meta).
/// </summary>
[RequireComponent(typeof(XROrigin))]
[DefaultExecutionOrder(-100)]
public class DepartJoueur : MonoBehaviour
{
    [Tooltip("Durée de suivi stable avant de placer le joueur (s).")]
    public float attenteStable = 0.3f;

    XROrigin origine;
    CharacterController corps;
    Vector3 depart;
    float cap, stable;
    bool enAttente = true, portait = true;
    readonly List<XRInputSubsystem> systemes = new List<XRInputSubsystem>();

    void Awake()
    {
        origine = GetComponent<XROrigin>();
        corps = GetComponent<CharacterController>();
        depart = transform.position;
        cap = transform.eulerAngles.y;
    }

    void OnEnable()
    {
        SubsystemManager.GetSubsystems(systemes);
        foreach (var s in systemes) s.trackingOriginUpdated += Demander;
    }

    void OnDisable()
    {
        foreach (var s in systemes) s.trackingOriginUpdated -= Demander;
    }

    void Demander(XRInputSubsystem _)
    {
        enAttente = true;
        stable = 0f;
    }

    void Update()
    {
        var tete = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (!tete.isValid) return;                                              // sans casque (éditeur, mesures) : rien à placer
        bool suivi = !tete.TryGetFeatureValue(CommonUsages.isTracked, out bool t) || t;
        bool porte = !tete.TryGetFeatureValue(CommonUsages.userPresence, out bool p) || p;
        if (porte && !portait) Demander(null);                                // casque remis : on a pu changer de place
        portait = porte;
        if (!enAttente) return;
        stable = suivi && porte ? stable + Time.unscaledDeltaTime : 0f;
        if (stable < attenteStable) return;
        enAttente = false;
        Placer();
    }

    /// <summary>Tête au point de départ, regard vers l'avant de la scène. La hauteur n'est pas touchée.</summary>
    public void Placer()
    {
        var cam = origine.Camera.transform;
        bool actif = corps != null && corps.enabled;
        if (actif) corps.enabled = false;                                       // sinon il annule le déplacement
        Vector3 regard = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
        if (regard.sqrMagnitude < 0.05f) regard = Vector3.ProjectOnPlane(-cam.up * Mathf.Sign(cam.forward.y), Vector3.up);   // regard presque vertical
        float ecart = Mathf.DeltaAngle(Quaternion.LookRotation(regard).eulerAngles.y, cap);
        transform.RotateAround(cam.position, Vector3.up, ecart);
        Vector3 d = depart - cam.position;
        d.y = 0f;
        transform.position += d;
        if (actif) corps.enabled = true;
        Debug.Log($"[Départ] joueur replacé : décalage {d.magnitude:0.00} m, rotation {ecart:0}°");
    }
}
