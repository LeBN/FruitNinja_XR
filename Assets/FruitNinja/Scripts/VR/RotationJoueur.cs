using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Applique le type de rotation choisi dans les Paramètres (instantanée par crans ou continue)
/// aux manettes du rig XRI, à chaque chargement de scène et à chaque changement de réglage.
/// Passe par la propriété « smoothTurnEnabled » du ControllerInputActionManager des Starter Assets.
/// </summary>
public static class RotationJoueur
{
    static bool appliquee;   // dernier choix transmis aux manettes

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialiser()
    {
        SceneManager.sceneLoaded += (_, __) => Appliquer();
        Parametres.Change += () => { if (Parametres.RotationContinue != appliquee) Appliquer(); };   // pas à chaque mouvement d'un curseur de volume
        Appliquer();
    }

    public static void Appliquer()
    {
        bool continue_ = appliquee = Parametres.RotationContinue;
        // Même les objets désactivés : une manette pas encore suivie est éteinte au chargement de la scène
        foreach (var comp in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (comp == null || comp.GetType().Name != "ControllerInputActionManager") continue;
            var prop = comp.GetType().GetProperty("smoothTurnEnabled");
            if (prop != null && prop.CanWrite) prop.SetValue(comp, continue_);
        }
    }
}
