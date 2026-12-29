using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Un calcul de physique par image du casque. Unity en fait 50 par seconde, alors que le casque affiche
/// 72 images : un fruit en vol restait immobile sur 3 images sur 10, puis rattrapait son retard.
/// </summary>
public class CadencePhysique : MonoBehaviour
{
    [Tooltip("Calculs par seconde. 0 : autant que le casque affiche d'images (sans casque, Unity garde ses 50).")]
    public float imagesParSeconde;

    readonly List<XRDisplaySubsystem> casque = new();

    void Update()
    {
        float f = imagesParSeconde;
        if (f <= 0f)
        {
            SubsystemManager.GetSubsystems(casque);
            if (casque.Count == 0 || !casque[0].TryGetDisplayRefreshRate(out f) || f <= 0f) return;
        }

        // Les images n'ont pas toutes la même durée : si le calcul tombait juste à la limite entre deux images,
        // l'une en aurait zéro et la suivante deux. On le garde au milieu, en changeant un peu son pas de temps.
        float retard = (float)(Time.timeAsDouble - Time.fixedTimeAsDouble) * f;   // 0 : le calcul vient d'être fait, 1 : le suivant est dû
        Time.fixedDeltaTime = (1f + 0.05f * (retard - 0.5f)) / f;
    }
}
