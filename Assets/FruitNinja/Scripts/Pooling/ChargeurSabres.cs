using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

/// <summary>
/// Apparence des sabres selon la plateforme, chargée par les Addressables (adresse « Sabre/PCVR » ou
/// « Sabre/Quest »). Les sabres gardent dans la scène leur logique (découpe, collider, sons, reflet) ;
/// seul le visuel (maillage + matériaux + textures) vient de la variante chargée, puis est posé sous
/// chaque sabre. Le reflet des lames (BladeShine) est relié au nouveau visuel.
/// En quittant la scène : visuels détruits, puis handle libéré (après la fermeture de la scène).
/// </summary>
[DefaultExecutionOrder(-400)]
public class ChargeurSabres : MonoBehaviour
{
    [Tooltip("Pour tester l'échec du chargement : adresse volontairement fausse.")]
    public bool simulerEchec;

    public static string Etat { get; private set; } = "non chargé";
    public static bool Pret { get; private set; }

    AsyncOperationHandle<GameObject> handle;
    readonly List<GameObject> visuels = new List<GameObject>();

    void Awake()
    {
        Pret = false;
        string adresse = "Sabre/" + (simulerEchec ? "Inexistant" : ChargeurEffets.Variante);
        Etat = "chargement " + adresse;
        float debut = Time.realtimeSinceStartup;
        handle = Addressables.LoadAssetAsync<GameObject>(adresse);
        handle.Completed += h =>
        {
            if (this == null) return;          // scène quittée pendant le chargement
            if (h.Status != AsyncOperationStatus.Succeeded || h.Result == null)
            {
                Etat = $"ÉCHEC {adresse} : les sabres gardent leur logique mais n'ont pas d'apparence chargée";
                Debug.LogError("[Addressables] " + Etat);
                return;
            }
            int n = 0;
            foreach (var sabre in FindObjectsByType<SwordSlicer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var v = Instantiate(h.Result, sabre.transform, false);
                v.name = h.Result.name;
                visuels.Add(v);
                if (sabre.TryGetComponent(out BladeShine reflet)) reflet.Relier(v.GetComponentInChildren<Renderer>());
                n++;
            }
            Pret = true;
            Etat = $"{h.Result.name} sur {n} sabre(s) ({(Time.realtimeSinceStartup - debut) * 1000f:0} ms)";
            Debug.Log("[Addressables] sabres : " + Etat);
        };
    }

    void OnDestroy()
    {
        // 1) visuels détruits (clones du prefab chargé) ; 2) handle libéré après la fermeture de la scène
        foreach (var v in visuels) if (v != null) Destroy(v);
        visuels.Clear();
        LiberationAddressables.ApresFermetureScene(handle);
        handle = default;
        Pret = false;
        Etat = "libéré";
    }
}
