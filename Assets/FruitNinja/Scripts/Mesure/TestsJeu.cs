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
        // Score de départ assez haut pour distinguer une pénalité (-3) de deux (-6) : il ne descend pas sous 0
        gm.AddScore(10);
        var enVol = ReserveObjets.Prendre(pomme, devant + Vector3.right * 0.5f, Quaternion.identity);
        var poolJus = ReserveObjets.Statistiques(EffetsJeu.Prefab(EffetsJeu.Type.Jus));
        int jusAvantBombe = poolJus.Actifs;
        s0 = gm.Score;
        var b = ReserveObjets.Prendre(lanceur.bombPrefab, devant, Quaternion.identity);
        sabres[0].SliceObject(b, b.transform.position);
        sabres[1].SliceObject(b, b.transform.position);
        int attendu = Mathf.Max(0, s0 - sabres[0].bombPenalty);
        Verifier("Double sabre sur une bombe", gm.Score == attendu, $"score {s0} -> {gm.Score} (attendu {attendu}, une seule pénalité)");
        Verifier("Bombe : les fruits en l'air éclatent", !enVol.activeSelf && poolJus.Actifs == jusAvantBombe + 1, $"fruit actif={enVol.activeSelf}, jus joués={poolJus.Actifs - jusAvantBombe}");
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

        // 7 bis. Le jus prend la couleur du fruit (et pas le blanc du matériau commun)
        yield return new WaitForSeconds(3.5f);   // plus aucune particule des tests précédents
        var lanceurFruits = FindFirstObjectByType<FruitSpawnerManager>();
        var modeles = new List<GameObject>(lanceurFruits.fruitPrefabs) { lanceurFruits.goldenFruitPrefab };
        foreach (var modele in modeles)
        {
            var fj = ReserveObjets.Prendre(modele, devant, Quaternion.identity);
            fj.GetComponent<Rigidbody>().isKinematic = true;
            Color? cj = SwordSlicer.FruitColor(fj);
            yield return null;
            Capturer($"jus_{modele.name}_fruit.png", devant);
            ReserveObjets.Rendre(fj);
            var ej = EffetsJeu.Jouer(EffetsJeu.Type.Jus, devant, cj);
            bool colore = cj.HasValue && Mathf.Max(cj.Value.r, cj.Value.g, cj.Value.b) - Mathf.Min(cj.Value.r, cj.Value.g, cj.Value.b) > 0.15f;
            Verifier($"Jus coloré : {modele.name}", colore, cj.HasValue ? "#" + ColorUtility.ToHtmlStringRGB(cj.Value) : "aucune couleur");
            yield return new WaitForSeconds(0.12f);
            Capturer($"jus_{modele.name}_effet.png", devant);
            ReserveObjets.Rendre(ej);
        }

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

        // 8 bis. La coupe suit le geste : vraie lame déplacée en ligne droite à travers le fruit
        var lame = Instantiate(sabres[0].gameObject).GetComponent<SwordSlicer>();   // sans casque, les sabres de la scène sont inactifs
        lame.transform.localScale = sabres[0].transform.lossyScale;
        lame.gameObject.SetActive(true);
        foreach (var (nomGeste, geste) in new[] { ("horizontal", Vector3.right), ("vertical", Vector3.down), ("diagonal", new Vector3(1, -1, 0).normalized), ("diagonal inverse", new Vector3(-1, -1, 0).normalized) })
            foreach (var (nomLieu, lieu) in new[] { ("centre", 0f), ("bord A", 0.55f), ("bord B", -0.55f) })
                yield return TesterGeste(lame, pomme, devant, nomGeste + ", " + nomLieu, geste, lieu, 5f);
        yield return TesterGeste(lame, pomme, devant, "trop lent", Vector3.right, 0f, lame.vitesseMinCoupe * 0.6f);
        Destroy(lame.gameObject);
        MesurerCoupe();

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

    // Fait passer une vraie lame à travers un fruit. lieu : décalage perpendiculaire au geste, en fraction du rayon (0 = centre).
    IEnumerator TesterGeste(SwordSlicer s, GameObject prefab, Vector3 centre, string nom, Vector3 geste, float lieu, float vitesse)
    {
        foreach (var m in FindObjectsByType<MorceauFruit>(FindObjectsSortMode.None)) ReserveObjets.Rendre(m.gameObject);
        var fruit = ReserveObjets.Prendre(prefab, centre, Quaternion.Euler(20, 35, 10));
        fruit.GetComponent<Rigidbody>().isKinematic = true;
        fruit.GetComponent<ObjetLance>().dureeVie = 1.5f;
        var bornes = fruit.GetComponent<Renderer>().bounds;
        // Les morceaux gardent les coordonnées locales du fruit : cette matrice redonne le plan au moment du coup,
        // avant que l'impulsion ne les écarte
        Matrix4x4 auCoup = fruit.transform.localToWorldMatrix;
        Vector3 normale = Vector3.Cross(Vector3.forward, geste);
        float rayon = Mathf.Min(bornes.extents.x, bornes.extents.y);
        Vector3 passage = bornes.center + normale * (rayon * lieu);

        s.transform.rotation = Quaternion.FromToRotation(s.endSlicePoint.position - s.startSlicePoint.position, Vector3.forward) * s.transform.rotation;
        Vector3 milieu = (s.startSlicePoint.position + s.endSlicePoint.position) / 2f - s.transform.position;
        float course = rayon * 2f;
        for (float d = -course; d <= course && fruit.activeSelf; d += vitesse * Time.deltaTime)
        {
            s.transform.position = passage - milieu + geste * d;
            yield return null;
        }
        bool coupe = !fruit.activeSelf;
        s.transform.position = Vector3.down * 20f;
        if (vitesse < s.vitesseMinCoupe)
        {
            bool dureeEcoulee = coupe && fruit.GetComponent<ObjetLance>().EtatActuel == ObjetLance.Etat.Sorti;
            Verifier($"Coupe : {nom}", !coupe || dureeEcoulee, $"{vitesse:0.0} m/s pour un minimum de {s.vitesseMinCoupe:0.0} : fruit {(coupe && !dureeEcoulee ? "coupé" : "intact")}");
            if (fruit.activeSelf) ReserveObjets.Rendre(fruit);
            yield break;
        }
        // Face de coupe = dernier sous-maillage des morceaux : angle et position réels du plan
        var morceaux = FindObjectsByType<MorceauFruit>(FindObjectsSortMode.None);
        float angle = 999f, distance = 999f;
        if (morceaux.Length == 2)
        {
            var mf = morceaux[0].GetComponent<MeshFilter>();
            var v = mf.sharedMesh.vertices;
            var idx = mf.sharedMesh.GetIndices(mf.sharedMesh.subMeshCount - 1);
            Vector3 n = Vector3.zero, moyenne = Vector3.zero;
            foreach (int i in idx) moyenne += auCoup.MultiplyPoint3x4(v[i]) / idx.Length;
            for (int i = 0; i + 2 < idx.Length; i += 3)
            {
                Vector3 p0 = auCoup.MultiplyPoint3x4(v[idx[i]]);
                n += Vector3.Cross(auCoup.MultiplyPoint3x4(v[idx[i + 1]]) - p0, auCoup.MultiplyPoint3x4(v[idx[i + 2]]) - p0);
            }
            angle = Vector3.Angle(n, normale);
            angle = Mathf.Min(angle, 180f - angle);
            distance = Mathf.Abs(Vector3.Dot(moyenne - passage, normale));
        }
        Verifier($"Coupe : {nom}", morceaux.Length == 2 && angle < 10f && distance < rayon * 0.3f, $"{morceaux.Length} morceaux, écart d'angle {angle:0.0}°, écart de position {distance * 100f:0.0} cm (rayon {rayon * 100f:0} cm)");
        foreach (var m in morceaux) { m.transform.SetPositionAndRotation(auCoup.GetPosition() + normale * (0.05f * Mathf.Sign(Vector3.Dot(auCoup.MultiplyPoint3x4(m.GetComponent<MeshFilter>().sharedMesh.bounds.center) - passage, normale))), auCoup.rotation); m.Corps.isKinematic = true; }
        Capturer($"plan_{nom.Replace(", ", "_").Replace(' ', '_')}.png", centre);   // moitiés juste écartées, pour voir le plan
        foreach (var m in morceaux) m.Corps.isKinematic = false;
        yield return new WaitForSeconds(0.06f);
        Capturer($"coupe_{nom.Replace(", ", "_").Replace(' ', '_')}.png", centre);
    }

    // Coût du calcul de coupe (EzySlice seul), par fruit : plan horizontal puis plans inclinés
    void MesurerCoupe()
    {
        var mat = sabres[0].crossSectionMaterial;
        foreach (var pf in lanceur.fruitPrefabs)
        {
            var o = Instantiate(pf, new Vector3(0, 50, 0), Quaternion.identity);
            Vector3 c = o.GetComponent<Renderer>().bounds.center;
            float Mesurer(Func<int, Vector3> normale, out float pire)
            {
                float somme = 0; pire = 0;
                for (int i = 0; i < 24; i++)
                {
                    var t = System.Diagnostics.Stopwatch.StartNew();
                    var h = EzySlice.SlicerExtensions.Slice(o, c, normale(i), mat);
                    float ms = (float)t.Elapsed.TotalMilliseconds;
                    if (i >= 4) { somme += ms; pire = Mathf.Max(pire, ms); }
                    if (h != null) { Destroy(h.upperHull); Destroy(h.lowerHull); }
                }
                return somme / 20f;
            }
            float mh = Mesurer(_ => Vector3.up, out float ph), mi = Mesurer(i => Quaternion.Euler(0, 0, i * 15f) * Vector3.up, out float pi);
            string l = $"[COUPE] {pf.name} : {o.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3} triangles, horizontale {mh:0.00} ms (pire {ph:0.00}), inclinée {mi:0.00} ms (pire {pi:0.00})";
            rapport.AppendLine(l); Debug.Log(l);
            Destroy(o);
        }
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
