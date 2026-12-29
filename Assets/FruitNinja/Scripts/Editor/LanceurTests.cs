#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Lance les tests automatiques de la Part 2 (TestsJeu) dans la scène de jeu, en mode Play.
/// Menu « Fruity Ninja > Tests > Pooling et Addressables », ou en ligne de commande :
///   Unity.exe -batchmode -projectPath . -executeMethod LanceurTests.Lancer [-testsCaptures dossier]
/// Code de sortie = nombre d'échecs ; résultats dans tests_resultats.txt et captures dans le dossier choisi.
/// </summary>
[InitializeOnLoad]
public static class LanceurTests
{
    const string Cle = "LanceurTests_Actif";
    const string CleDossier = "LanceurTests_Dossier";
    static bool ajoute;
    static double debut = -1;

    static LanceurTests()
    {
        if (!SessionState.GetBool(Cle, false)) return;
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += Arret;
    }

    // Play arrêté avant la fin : sans cela, les tests repartiraient tout seuls à la partie suivante
    static void Arret(PlayModeStateChange etat)
    {
        if (etat != PlayModeStateChange.ExitingPlayMode) return;
        SessionState.EraseBool(Cle);
        EditorApplication.update -= Tick;
        EditorApplication.playModeStateChanged -= Arret;
    }

    [MenuItem("Fruity Ninja/Tests/Pooling et Addressables")]
    public static void Lancer()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;   // sinon la scène en cours serait perdue
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-testsCaptures");
        string dossier = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "Tests");
        Directory.CreateDirectory(dossier);
        SessionState.SetString(CleDossier, dossier);
        EditorSceneManager.OpenScene("Assets/FruitNinja/Scenes/Game.unity");
        SessionState.SetBool(Cle, true);
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        if (debut < 0) debut = EditorApplication.timeSinceStartup;
        if (!ajoute)
        {
            TestsJeu.DossierCaptures = SessionState.GetString(CleDossier, "");
            new GameObject("TestsJeu").AddComponent<TestsJeu>();
            ajoute = true;
            return;
        }
        bool delai = EditorApplication.timeSinceStartup - debut > 600;
        if (!TestsJeu.Termine && !delai) return;
        SessionState.EraseBool(Cle);
        EditorApplication.update -= Tick;
        Debug.Log(delai ? "[TEST] délai dépassé" : $"[TEST] fin : {TestsJeu.Echecs} échec(s)");
        if (Application.isBatchMode) EditorApplication.Exit(delai ? 99 : TestsJeu.Echecs);
        else EditorApplication.ExitPlaymode();
    }
}
#endif
