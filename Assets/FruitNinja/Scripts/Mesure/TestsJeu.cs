using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Tests automatiques de la Part 2, exécutés dans la scène de jeu (lancés par le menu
/// « Fruity Ninja > Tests > Pooling et Addressables » ou en ligne de commande) :
/// double comptage, réinitialisation des objets réutilisés, durée de vie, effets en rafale,
/// teinte sans accumulation, maillages des morceaux libérés, plusieurs parties de suite, échec du
/// chargement Addressables. Chaque test écrit « [TEST] OK » ou « [TEST] ECHEC » ; des captures servent
/// aux vérifications visuelles.
/// </summary>
public class TestsJeu : MonoBehaviour
{
    public static string DossierCaptures;
    public static bool Termine { get; private set; }
    public static int Echecs { get; private set; }

    readonly StringBuilder rapport = new StringBuilder();
    GameManager gm;
    SwordSlicer[] sabres;
    FruitSpawnerManager lanceur;
    Camera cam;

    void Start() => StartCoroutine(Executer());

    void Verifier(string nom, bool ok, string detail)
    {
        string ligne = $"[TEST] {(ok ? "OK    " : "ECHEC ")} {nom} — {detail}";
        if (!ok) Echecs++;
        rapport.AppendLine(ligne);
        if (ok) Debug.Log(ligne); else Debug.LogError(ligne);
    }

    IEnumerator Executer()
    {
        yield return new WaitForSeconds(2f);
        gm = FindFirstObjectByType<GameManager>();
        sabres = FindObjectsByType<SwordSlicer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        lanceur = FindFirstObjectByType<FruitSpawnerManager>();
        foreach (var s in sabres) if (s.gameManager == null && gm != null) s.gameManager = gm.gameObject;
        cam = new GameObject("CamTests").AddComponent<Camera>();
        cam.fieldOfView = 55f;
        Verifier("Scène prête", gm != null && sabres.Length >= 2 && lanceur != null, $"GameManager={gm != null}, sabres={sabres.Length}, lanceur={lanceur != null}");
        if (gm == null || sabres.Length < 2 || lanceur == null) { Fin(); yield break; }

        for (float t = 0; t < 5f && !ChargeurEffets.Pret; t += Time.deltaTime) yield return null;
        Verifier("Effets chargés (Addressables)", ChargeurEffets.Pret, ChargeurEffets.Etat);

        Vector3 p = cam.transform.position = new Vector3(0f, 1.5f, 0.4f);
        cam.transform.rotation = Quaternion.LookRotation(Vector3.forward);
        Vector3 devant = new Vector3(0f, 1.5f, 1.4f);
        var pomme = lanceur.fruitPrefabs[0];

        // 1. Stock initial préparé avant la partie
        var stats = ReserveObjets.Statistiques(pomme);
        Verifier("Stock initial", stats != null && stats.Inactifs >= lanceur.stockParFruit, stats != null ? $"{stats.Inactifs} pomme(s) inactive(s) prêtes, {stats.creations} créée(s)" : "pas de pool");

        // 2. Fruit touché par les deux sabres dans la même image : +1 seulement
        int s0 = gm.Score;
        var f = ReserveObjets.Prendre(pomme, devant, Quaternion.identity);
        sabres[0].SliceObject(f, f.transform.position);
        sabres[1].SliceObject(f, f.transform.position);
        Verifier("Double sabre sur un fruit", gm.Score == s0 + 1, $"score {s0} -> {gm.Score} (attendu +1)");
        Verifier("Fruit coupé rendu à la réserve", !f.activeSelf, $"actif après coupe = {f.activeSelf}");
        yield return null;

        // 3. Bombe touchée par les deux sabres : une seule pénalité
        s0 = gm.Score;
        var b = ReserveObjets.Prendre(lanceur.bombPrefab, devant, Quaternion.identity);
        sabres[0].SliceObject(b, b.transform.position);
        sabres[1].SliceObject(b, b.transform.position);
        int attendu = Mathf.Max(0, s0 - sabres[0].bombPenalty);
        Verifier("Double sabre sur une bombe", gm.Score == attendu, $"score {s0} -> {gm.Score} (attendu {attendu}, une seule pénalité)");
        yield return new WaitForSeconds(0.3f);
        Capturer("test_explosion.png", devant);

        // 4. Réutilisation : même instance, état remis à zéro
        var f1 = ReserveObjets.Prendre(pomme, devant, Quaternion.identity);
        int id1 = f1.GetInstanceID();
        var rb1 = f1.GetComponent<Rigidbody>();
        rb1.linearVelocity = new Vector3(2, 5, 0);
        f1.transform.localScale *= 3f;     // état « sale » volontaire
        sabres[0].SliceObject(f1, f1.transform.position);
        yield return null;
        var f2 = ReserveObjets.Prendre(pomme, devant + Vector3.right * 0.3f, Quaternion.Euler(0, 45, 0));
        var l2 = f2.GetComponent<ObjetLance>();
        var rb2 = f2.GetComponent<Rigidbody>();
        bool memeInstance = f2.GetInstanceID() == id1;
        bool propre = l2 != null && !l2.Resolu && rb2.linearVelocity.sqrMagnitude < 1e-6f && Vector3.Distance(f2.transform.position, devant + Vector3.right * 0.3f) < 1e-3f
                      && Vector3.Distance(f2.transform.localScale, pomme.transform.localScale) < 1e-3f && f2.GetComponent<Collider>().enabled && f2.GetComponent<Renderer>().enabled;
        var st = ReserveObjets.Statistiques(pomme);
        Verifier("Réutilisation d'une instance", memeInstance || (st != null && st.reutilisations > 0), $"même instance = {memeInstance}, réutilisations = {st?.reutilisations}");
        Verifier("Objet réutilisé remis à zéro", propre, $"résolu={l2?.Resolu}, vitesse={rb2.linearVelocity}, échelle={f2.transform.localScale} (prefab {pomme.transform.localScale}), collider/renderer actifs");
        f2.GetComponent<Rigidbody>().isKinematic = true;
        yield return new WaitForSeconds(0.1f);
        Capturer("test_fruit_reutilise.png", devant);
        f2.GetComponent<Rigidbody>().isKinematic = false;

        // 5. Durée de vie : retour automatique à la réserve
        yield return new WaitForSeconds(1.6f);
        Verifier("Retour automatique (durée de vie 1,5 s)", !f2.activeSelf && l2.EtatActuel == ObjetLance.Etat.Sorti, $"actif={f2.activeSelf}, état={l2.EtatActuel}");

        // 6. Effets en rafale (20 jus en 10 images) puis tous rendus
        var jus = EffetsJeu.Prefab(EffetsJeu.Type.Jus);
        int vivants = 0;
        var effets = new List<GameObject>();
        for (int i = 0; i < 20; i++)
        {
            effets.Add(EffetsJeu.Jouer(EffetsJeu.Type.Jus, devant + UnityEngine.Random.insideUnitSphere * 0.3f, Color.red));
            if (i % 2 == 1) yield return null;
        }
        foreach (var e in effets) if (e != null && e.activeSelf && e.GetComponentInChildren<ParticleSystem>().IsAlive(true)) vivants++;
        var sj = ReserveObjets.Statistiques(jus);
        Verifier("Effets rapprochés (20 jus)", vivants >= 18, $"{vivants}/20 effets actifs et vivants, instances du pool = {sj?.Total}");
        Capturer("test_jus_rafale.png", devant);
        yield return new WaitForSeconds(3.5f);
        sj = ReserveObjets.Statistiques(jus);
        Verifier("Effets rendus après la fin des particules", sj != null && sj.Actifs == 0, $"actifs={sj?.Actifs}, inactifs={sj?.Inactifs}");

        // 7. Teinte : recalculée depuis la couleur d'origine (pas d'accumulation)
        var e1 = EffetsJeu.Jouer(EffetsJeu.Type.Jus, devant, Color.red);
        var ps = e1.GetComponentInChildren<ParticleSystem>();
        Color c1 = ps.main.startColor.color;
        ReserveObjets.Rendre(e1);
        var e2 = EffetsJeu.Jouer(EffetsJeu.Type.Jus, devant, Color.green);
        Color c2 = e2.GetComponentInChildren<ParticleSystem>().main.startColor.color;
        bool sansAccumulation = c2.g > 0.05f && c2.r < 0.01f;
        Verifier("Teinte du jus sans accumulation", e1 == e2 ? sansAccumulation : true, $"même instance={e1 == e2}, rouge={c1}, puis vert={c2}");
        yield return new WaitForSeconds(0.15f);
        Capturer("test_jus_vert_apres_rouge.png", devant);

        // 8. Morceaux : porte-morceaux réutilisés, maillages générés libérés au retour
        var f3 = ReserveObjets.Prendre(pomme, devant, Quaternion.identity);
        f3.GetComponent<Rigidbody>().isKinematic = true;
        sabres[0].SliceObject(f3, f3.transform.position);
        var morceaux = new List<MorceauFruit>(FindObjectsByType<MorceauFruit>(FindObjectsSortMode.None));
        var maillages = new List<Mesh>();
        foreach (var m in morceaux) maillages.Add(m.GetComponent<MeshFilter>().sharedMesh);
        Verifier("Morceaux de la coupe", morceaux.Count >= 2, $"{morceaux.Count} morceaux actifs");
        yield return new WaitForSeconds(0.2f);
        Capturer("test_morceaux.png", devant);
        foreach (var m in morceaux) ReserveObjets.Rendre(m.gameObject);
        yield return null;
        int liberes = 0;
        foreach (var m in maillages) if (m == null) liberes++;
        Verifier("Maillages des morceaux libérés", liberes == maillages.Count, $"{liberes}/{maillages.Count} maillages détruits au retour à la réserve");

        // 9. Plusieurs parties de suite : pas de croissance des réserves
        var totaux = new List<int>();
        for (int partie = 1; partie <= 3; partie++)
        {
            var selecteur = FindFirstObjectByType<DifficultySelector>();
            foreach (var df in FindObjectsByType<DifficultyFruit>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (df.difficulty == Difficulty.Hardcore) df.OnSliced();
            gm.SetGameDuration(12f);
            yield return new WaitForSeconds(1.5f);
            var start = GameObject.FindWithTag("StartButton");
            if (start == null) { Verifier($"Partie {partie}", false, "pas de fruit START"); break; }
            sabres[0].SliceObject(start, start.transform.position);
            float debut = Time.time;
            yield return new WaitForSeconds(0.5f);
            while (gm.PartieEnCours && Time.time - debut < 40f)
            {
                foreach (var o in FindObjectsByType<ObjetLance>(FindObjectsSortMode.None))
                    if (!o.Resolu && o.type != ObjetLance.Type.Bombe && o.GetComponent<Rigidbody>().linearVelocity.y < 0f) sabres[0].SliceObject(o.gameObject, o.transform.position);
                yield return null;
            }
            yield return new WaitForSeconds(1f);
            int total = 0, actifs = 0;
            foreach (var pool in ReserveObjets.Instance.Pools)
                if (pool.prefab.TryGetComponent(out ObjetLance _)) { total += pool.Total; actifs += pool.Actifs; }
            totaux.Add(total);
            Verifier($"Partie {partie} (Hardcore, 12 s)", actifs == 0, $"{total} objets lancés en réserve, {actifs} encore actifs après la fin");
        }
        if (totaux.Count == 3) Verifier("Réserves stables sur 3 parties", totaux[2] <= totaux[0] + 2, $"objets lancés en réserve : {string.Join(" -> ", totaux)}");

        // 10. Échec du chargement Addressables : le jeu continue sans effet
        var jusAvant = EffetsJeu.Prefab(EffetsJeu.Type.Jus);
        var explosionAvant = EffetsJeu.Prefab(EffetsJeu.Type.Explosion);
        EffetsJeu.Retirer(EffetsJeu.Type.Jus);
        EffetsJeu.Retirer(EffetsJeu.Type.Explosion);
        var go = new GameObject("ChargeurEchec");
        go.SetActive(false);
        var ch = go.AddComponent<ChargeurEffets>();
        ch.simulerEchec = true;
        go.SetActive(true);
        for (float t = 0; t < 5f && !ChargeurEffets.Etat.StartsWith("ÉCHEC"); t += Time.deltaTime) yield return null;
        s0 = gm.Score;
        var f4 = ReserveObjets.Prendre(pomme, devant, Quaternion.identity);
        bool exception = false;
        try { sabres[0].SliceObject(f4, f4.transform.position); } catch (Exception ex) { exception = true; Debug.LogException(ex); }
        Verifier("Échec du chargement géré", ChargeurEffets.Etat.StartsWith("ÉCHEC") && !exception && gm.Score == s0 + 1, $"état « {ChargeurEffets.Etat} », coupe sans effet ni exception, score +{gm.Score - s0}");
        Destroy(go);
        yield return null;
        EffetsJeu.Enregistrer(EffetsJeu.Type.Jus, jusAvant);
        EffetsJeu.Enregistrer(EffetsJeu.Type.Explosion, explosionAvant);

        Fin();
    }

    void Capturer(string nom, Vector3 cible)
    {
        if (string.IsNullOrEmpty(DossierCaptures)) return;
        cam.transform.LookAt(cible);
        var rt = new RenderTexture(800, 600, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(800, 600, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 800, 600), 0, 0);
        tex.Apply();
        File.WriteAllBytes(Path.Combine(DossierCaptures, nom), tex.EncodeToPNG());
        cam.targetTexture = null;
        RenderTexture.active = null;
        Destroy(rt);
        Destroy(tex);
    }

    void Fin()
    {
        rapport.AppendLine($"Total : {Echecs} échec(s)");
        string dossier = string.IsNullOrEmpty(DossierCaptures) ? Application.persistentDataPath : DossierCaptures;
        File.WriteAllText(Path.Combine(dossier, "tests_resultats.txt"), rapport.ToString());
        Debug.Log($"[TEST] TERMINE : {Echecs} échec(s)");
        Termine = true;
    }
}
