#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds du jeu en un clic (menu « Fruity Ninja > Builds ») ou en ligne de commande :
///   Unity.exe -batchmode -nographics -buildTarget Android -projectPath . -executeMethod ConstructionBuilds.Quest
///   Unity.exe -batchmode -nographics -buildTarget Win64   -projectPath . -executeMethod ConstructionBuilds.Windows
/// Les deux versions contiennent les 5 scènes ; le décor affiché par défaut dépend de la plateforme
/// (option « Décor détaillé » : activée sur PC, désactivée sur Quest).
/// Dossier de sortie : variable d'environnement FRUITNINJA_BUILDS, sinon « Builds/ » à côté du projet.
///
/// Signature de l'APK : si « Signature/FruityNinjaVR.keystore » existe à la racine du projet (dossier
/// ignoré par git), l'APK est signé avec cette clé, toujours la même, pour que les mises à jour gardent
/// les données du jeu sur le casque (classement, réglages). Sans ce fichier, Unity signe avec la clé
/// de débogage de la machine. La clé du projet est une copie de la clé de débogage d'origine
/// (mot de passe « android », alias « androiddebugkey ») : même signature que les APK déjà installés.
///
/// Addressables : avant chaque build, seuls les groupes de la plateforme cible sont inclus
/// (« *_PCVR » pour Windows, « *_Quest » pour Android), puis le contenu Addressables est généré.
/// Le nom d'un groupe ne filtre rien à lui seul : c'est le réglage « Include In Build » qui décide.
/// </summary>
public static class ConstructionBuilds
{
    static readonly string[] Scenes =
    {
        "Assets/FruitNinja/Scenes/MainMenu.unity",
        "Assets/FruitNinja/Scenes/Game.unity",
        "Assets/FruitNinja/Scenes/Debug_Fruits.unity",
        "Assets/FruitNinja/Scenes/MainMenu_ToonScapes.unity",
        "Assets/FruitNinja/Scenes/Game_ToonScapes.unity",
    };

    static string Racine => Directory.GetParent(Application.dataPath).FullName;

    static string Sortie => Environment.GetEnvironmentVariable("FRUITNINJA_BUILDS") ?? Path.Combine(Racine, "Builds");

    static string CleProjet => Path.Combine(Racine, "Signature", "FruityNinjaVR.keystore");

    [MenuItem("Fruity Ninja/Builds/Meta Quest (APK)")]
    public static void Quest()
    {
        EditorUserBuildSettings.buildAppBundle = false;
        bool cle = File.Exists(CleProjet);
        if (cle)
        {
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = CleProjet;
            PlayerSettings.Android.keystorePass = "android";
            PlayerSettings.Android.keyaliasName = "androiddebugkey";
            PlayerSettings.Android.keyaliasPass = "android";
            Debug.Log("[Build] APK signé avec la clé du projet (Signature/FruityNinjaVR.keystore)");
        }
        BuildResult resultat;
        try
        {
            resultat = Construire(BuildTarget.Android, Path.Combine(Sortie, "Quest", "FruityNinjaVR_Quest.apk"));
        }
        finally
        {
            // Réglage remis par défaut : aucun chemin local enregistré dans les réglages du projet
            if (cle)
            {
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.Android.keystoreName = "";
                AssetDatabase.SaveAssets();
            }
        }
        if (Application.isBatchMode) EditorApplication.Exit(resultat == BuildResult.Succeeded ? 0 : 1);
    }

    [MenuItem("Fruity Ninja/Builds/Windows PCVR")]
    public static void Windows()
    {
        var resultat = Construire(BuildTarget.StandaloneWindows64, Path.Combine(Sortie, "Windows_PCVR", "FruityNinjaVR.exe"));
        if (Application.isBatchMode) EditorApplication.Exit(resultat == BuildResult.Succeeded ? 0 : 1);
    }

    /// <summary>
    /// Options pour les builds de mesure (variables d'environnement, toutes facultatives) :
    ///   FRUITNINJA_DEV=1         build « Development » (Profiler, compteurs de rendu) ;
    ///   FRUITNINJA_ID=suffixe    identifiant d'application distinct (ex. « part1 » : la Part 1 et la
    ///                            Part 2 coexistent sur le casque) ;
    ///   FRUITNINJA_NOM=texte     nom affiché de l'application.
    /// Les réglages d'origine sont remis après le build.
    /// </summary>
    /// <summary>Inclut seulement les groupes de la plateforme, génère le contenu Addressables, liste les bundles.</summary>
    public static bool GenererAddressables(BuildTarget cible)
    {
        var reglages = AddressableAssetSettingsDefaultObject.Settings;
        if (reglages == null) { Debug.LogWarning("[Build] pas de réglages Addressables"); return true; }
        string garder = cible == BuildTarget.Android ? "_Quest" : "_PCVR";
        string exclure = cible == BuildTarget.Android ? "_PCVR" : "_Quest";
        foreach (var g in reglages.groups)
        {
            var schema = g != null ? g.GetSchema<BundledAssetGroupSchema>() : null;
            if (schema == null) continue;
            schema.IncludeInBuild = !g.Name.EndsWith(exclure);
            Debug.Log($"[Build] Addressables : groupe {g.Name} {(schema.IncludeInBuild ? "INCLUS" : "exclu")} ({g.entries.Count} entrée(s))");
        }
        AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult resultat);
        if (!string.IsNullOrEmpty(resultat.Error)) { Debug.LogError("[Build] Addressables : " + resultat.Error); return false; }
        foreach (var b in resultat.AssetBundleBuildResults)
            Debug.Log($"[Build] Addressables : bundle {Path.GetFileName(b.FilePath)} (groupe {b.SourceAssetGroup?.Name}, {new FileInfo(b.FilePath).Length / 1024f:0} Ko)");
        Debug.Log($"[Build] Addressables générés pour {cible} (groupes « *{garder} ») en {resultat.Duration:0.0} s");
        return true;
    }

    static void RetablirAddressables()
    {
        var reglages = AddressableAssetSettingsDefaultObject.Settings;
        if (reglages == null) return;
        foreach (var g in reglages.groups)
        {
            var schema = g != null ? g.GetSchema<BundledAssetGroupSchema>() : null;
            if (schema != null) schema.IncludeInBuild = true;
        }
        AssetDatabase.SaveAssets();
    }

    static BuildResult Construire(BuildTarget cible, string chemin)
    {
        BrumeToonScapes.Brancher();
        Directory.CreateDirectory(Path.GetDirectoryName(chemin));
        if (!GenererAddressables(cible)) { RetablirAddressables(); return BuildResult.Failed; }
        var scenes = Scenes.Where(File.Exists).ToArray();
        bool dev = Environment.GetEnvironmentVariable("FRUITNINJA_DEV") == "1";
        string suffixe = Environment.GetEnvironmentVariable("FRUITNINJA_ID");
        string nom = Environment.GetEnvironmentVariable("FRUITNINJA_NOM");
        var groupe = BuildPipeline.GetBuildTargetGroup(cible);
        var cibleNommee = UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(groupe);
        string idOrigine = PlayerSettings.GetApplicationIdentifier(cibleNommee);
        string nomOrigine = PlayerSettings.productName;
        try
        {
            if (!string.IsNullOrEmpty(suffixe)) PlayerSettings.SetApplicationIdentifier(cibleNommee, idOrigine + "." + suffixe);
            if (!string.IsNullOrEmpty(nom)) PlayerSettings.productName = nom;
            var options = dev ? BuildOptions.Development : BuildOptions.None;
            var rapport = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = scenes, locationPathName = chemin, target = cible, options = options });
            var r = rapport.summary;
            Debug.Log($"[Build] {cible} : {r.result}, {r.totalErrors} erreur(s), {r.totalTime:mm\\:ss}, sortie {chemin}{(dev ? " (Development)" : "")}, id {PlayerSettings.GetApplicationIdentifier(cibleNommee)}");
            return r.result;
        }
        finally
        {
            PlayerSettings.SetApplicationIdentifier(cibleNommee, idOrigine);
            PlayerSettings.productName = nomOrigine;
            RetablirAddressables();
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
