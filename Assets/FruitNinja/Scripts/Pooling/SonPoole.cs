using UnityEngine;

/// <summary>
/// Source sonore 3D réutilisable (SonSpatial) : rendue à la réserve à la fin de son clip.
/// En Part 1, chaque son créait un GameObject et une AudioSource, détruits ensuite.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class SonPoole : MonoBehaviour, IReinitialisable
{
    float fin;
    AudioSource source;

    public AudioSource Source => source != null ? source : (source = GetComponent<AudioSource>());

    public void Lancer(AudioClip clip, float volume, float pitch)
    {
        var s = Source;
        s.clip = clip;
        s.volume = volume;
        s.pitch = pitch;
        s.Play();
        fin = Time.time + clip.length / Mathf.Max(0.01f, pitch) + 0.1f;
    }

    public void OnPrendre() => fin = Time.time + 10f;

    public void OnRendre()
    {
        var s = Source;
        s.Stop();
        s.clip = null;
    }

    void Update()
    {
        if (Time.time >= fin) ReserveObjets.Rendre(gameObject);
    }
}
