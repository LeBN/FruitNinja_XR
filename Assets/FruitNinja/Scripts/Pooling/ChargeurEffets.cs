using System.Collections;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

/// <summary>
/// Charge, dans la scène où il se trouve (jeu, debug), les effets de la plateforme courante via les
/// Addressables, puis alimente les réserves :
///
/// 1. plateforme identifiée à l'exécution (Application.platform) : Android → « Quest », sinon « PCVR » ;
/// 2. chargement asynchrone des adresses « FX/Jus/{variante} » et « FX/Explosion/{variante} » ; les
///    prefabs ne sont utilisés qu'une fois le chargement réussi ;
/// 3. stock initial préparé dans la réserve, puis effets déclenchés à partir des instances disponibles ;
/// 4. en quittant la scène : les clones (actifs et rangés) sont détruits, puis les handles sont libérés
///    après la fermeture de la scène (LiberationAddressables). Un handle reste donc ouvert tant que des
///    clones de son prefab existent ;
/// 5. en cas d'échec (adresse absente du build, contenu non généré...) : message d'erreur, effet
///    indisponible, le jeu continue sans lui.
/// </summary>
[DefaultExecutionOrder(-400)]
public class ChargeurEffets : MonoBehaviour
{
    [Tooltip("Stock initial du jus : plusieurs fruits peuvent être coupés en moins d'une seconde.")]
    public int stockJus = 6;
    [Tooltip("Stock initial de l'explosion : une bombe coupée à la fois en pratique.")]
    public int stockExplosion = 2;
    [Tooltip("Pour tester l'échec du chargement : adresse volontairement fausse.")]
    public bool simulerEchec;

    public static string Variante => Application.platform == RuntimePlatform.Android ? "Quest" : "PCVR";

    /// <summary>État lisible du chargement (affiché par la galerie de debug, lu par les tests).</summary>
    public static string Etat { get; private set; } = "non chargé";
    public static bool Pret { get; private set; }
    /// <summary>Durée du dernier chargement réussi (ms).</summary>
    public static float DureeMs { get; private set; }

    AsyncOperationHandle<GameObject> handleJus, handleExplosion;

    void Awake()
    {
        Pret = false;
        StartCoroutine(Charger());
    }

    IEnumerator Charger()
    {
        string v = Variante;
        string suffixe = simulerEchec ? "Inexistant" : v;
        Etat = $"chargement {v}...";
        float debut = Time.realtimeSinceStartup;
        handleJus = Addressables.LoadAssetAsync<GameObject>($"FX/Jus/{suffixe}");
        handleExplosion = Addressables.LoadAssetAsync<GameObject>($"FX/Explosion/{suffixe}");
        yield return handleJus;
        yield return handleExplosion;

        bool jusOk = handleJus.Status == AsyncOperationStatus.Succeeded && handleJus.Result != null;
        bool explosionOk = handleExplosion.Status == AsyncOperationStatus.Succeeded && handleExplosion.Result != null;
        if (jusOk)
        {
            EffetsJeu.Enregistrer(EffetsJeu.Type.Jus, handleJus.Result);
            ReserveObjets.Prechauffer(handleJus.Result, stockJus);
        }
        if (explosionOk)
        {
            EffetsJeu.Enregistrer(EffetsJeu.Type.Explosion, handleExplosion.Result);
            ReserveObjets.Prechauffer(handleExplosion.Result, stockExplosion);
        }
        float ms = (Time.realtimeSinceStartup - debut) * 1000f;
        Pret = jusOk && explosionOk;
        if (Pret) DureeMs = ms;
        Etat = Pret
            ? $"{v} : {handleJus.Result.name} + {handleExplosion.Result.name}, chargés en {ms:0} ms"
            : $"ÉCHEC {v} : jus {(jusOk ? "ok" : "absent")}, explosion {(explosionOk ? "ok" : "absente")} — le jeu continue sans effet";
        if (Pret) Debug.Log($"[Addressables] effets {Etat}");
        else Debug.LogError($"[Addressables] {Etat}");
    }

    void OnDestroy()
    {
        // 1) clones détruits (réserve comprise) ; 2) handles libérés après la fermeture de la scène
        int n = Detruire(handleJus, EffetsJeu.Type.Jus) + Detruire(handleExplosion, EffetsJeu.Type.Explosion);
        LiberationAddressables.ApresFermetureScene(handleJus);
        LiberationAddressables.ApresFermetureScene(handleExplosion);
        handleJus = default;
        handleExplosion = default;
        Pret = false;
        Etat = "libéré";
        Debug.Log($"[Addressables] effets : {n} clone(s) détruit(s), handles libérés après la fermeture de la scène");
    }

    static int Detruire(AsyncOperationHandle<GameObject> handle, EffetsJeu.Type type)
    {
        if (!handle.IsValid() || handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null) return 0;
        if (EffetsJeu.Prefab(type) == handle.Result) EffetsJeu.Retirer(type);
        var stats = ReserveObjets.Statistiques(handle.Result);
        int n = stats != null ? stats.Total : 0;
        ReserveObjets.Vider(handle.Result, false);
        return n;
    }
}
