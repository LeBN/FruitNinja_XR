using UnityEngine;

/// <summary>
/// Dit si le code est compilé pour le Quest (symbole UNITY_ANDROID : dans l'éditeur, c'est la plateforme active).
/// Sert au décor par défaut et au nombre d'étincelles de START. Les effets et les sabres sont choisis autrement,
/// au lancement et par leur adresse (ChargeurEffets, ChargeurSabres) : Pick n'est plus que le repli du sabre.
/// </summary>
public static class PlatformFx
{
#if UNITY_ANDROID
    public const bool IsQuest = true;
#else
    public const bool IsQuest = false;
#endif

    public static GameObject Pick(GameObject pcvr, GameObject quest)
    {
        if (IsQuest && quest != null) return quest;
        return pcvr != null ? pcvr : quest;
    }
}
