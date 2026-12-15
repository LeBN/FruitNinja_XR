using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;

/// <summary>
/// Libère les handles Addressables d'une scène APRÈS sa fermeture.
/// Quand on quitte une scène, ses objets (dont les clones des prefabs chargés, actifs ou rangés dans
/// une réserve) sont détruits dans un ordre que Unity ne garantit pas. L'événement sceneUnloaded arrive
/// une fois TOUS ces objets détruits : libérer les handles à ce moment-là garantit qu'aucun clone ne
/// survit à la ressource dont il dépend.
/// </summary>
public static class LiberationAddressables
{
    static readonly List<AsyncOperationHandle> enAttente = new List<AsyncOperationHandle>();
    static bool abonne;

    public static int EnAttente => enAttente.Count;

    public static void ApresFermetureScene(AsyncOperationHandle handle)
    {
        if (!handle.IsValid()) return;
        enAttente.Add(handle);
        if (!abonne)
        {
            SceneManager.sceneUnloaded += Liberer;
            abonne = true;
        }
    }

    static void Liberer(Scene scene)
    {
        if (enAttente.Count == 0) return;
        int n = 0;
        foreach (var h in enAttente)
            if (h.IsValid()) { Addressables.Release(h); n++; }
        enAttente.Clear();
        Debug.Log($"[Addressables] {n} handle(s) libéré(s) après la fermeture de « {scene.name} »");
    }
}
