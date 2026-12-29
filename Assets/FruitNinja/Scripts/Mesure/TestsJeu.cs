using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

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

    Action remettreScores;

    void Awake() => remettreScores = Classement.MettreDeCote();
    void OnDestroy() => remettreScores();   // Play arrêté avant la fin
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

        // Coupe rasante (moitiés sans face), puis vraie coupe de la même instance : la chair doit réapparaître
        var rasee = ReserveObjets.Prendre(pomme, devant, Quaternion.identity);
        var chair = sabres[0].crossSectionMaterial;
        int sansFace = rasee.GetComponent<ObjetLance>().MateriauxCoupe(chair, 1).Length, avecFace = rasee.GetComponent<ObjetLance>().MateriauxCoupe(chair, 2).Length;
        Verifier("Chair visible après une coupe rasante", sansFace == 1 && avecFace == 2, $"{sansFace} matériau(x) sans face, {avecFace} avec");
        ReserveObjets.Rendre(rasee);

        // 8 bis. La coupe suit le geste : vraie lame déplacée en ligne droite à travers le fruit
        Time.captureDeltaTime = 1f / 72f;                     // cadence du casque, quelle que soit la machine
        var lame = Instantiate(sabres[0].gameObject).GetComponent<SwordSlicer>();   // sans casque, les sabres de la scène sont inactifs
        lame.transform.localScale = sabres[0].transform.lossyScale;
        lame.gameObject.SetActive(true);
        foreach (var (nomGeste, geste) in new[] { ("horizontal", Vector3.right), ("vertical", Vector3.down), ("diagonal", new Vector3(1, -1, 0).normalized), ("diagonal inverse", new Vector3(-1, -1, 0).normalized) })
            foreach (var (nomLieu, lieu) in new[] { ("centre", 0f), ("bord A", 0.55f), ("bord B", -0.55f) })
                yield return TesterGeste(lame, pomme, devant, nomGeste + ", " + nomLieu, geste, lieu, 5f);
        yield return TesterGeste(lame, pomme, devant, "trop lent", Vector3.right, 0f, lame.vitesseMinCoupe * 0.6f);
        yield return TesterContacts(lame, pomme, devant);
        Destroy(lame.gameObject);
        TesterDepart();
        yield return TesterCadence(pomme, devant);
        yield return TesterApparition(devant);
        yield return TesterBoutonA();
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

        yield return TesterGalerie();
        Fin();
    }

    // 11. La galerie de debug a son propre sabre, qu'aucun autre test ne voit : il doit couper comme celui du jeu
    IEnumerator TesterGalerie()
    {
        DontDestroyOnLoad(gameObject);
        yield return SceneManager.LoadSceneAsync("Debug_Fruits");
        Time.captureDeltaTime = 1f / 72f;                     // une image trop longue ferait sauter la lame par-dessus la pomme
        for (float t = 0; t < 6f && !(ChargeurSabres.Pret && ChargeurEffets.Pret); t += Time.deltaTime) yield return null;
        cam = new GameObject("CamTests").AddComponent<Camera>();
        cam.fieldOfView = 55f;
        ObjetLance Pomme() => FindObjectsByType<ObjetLance>(FindObjectsSortMode.None).FirstOrDefault(o => o.name.StartsWith("Fruit_Pomme"));
        var origine = FindFirstObjectByType<SwordSlicer>(FindObjectsInactive.Include);
        var fruit = Pomme();
        if (origine == null || fruit == null) { Verifier("Galerie de debug", false, $"sabre={origine != null}, pomme={fruit != null}"); yield break; }

        var lame = Instantiate(origine.gameObject).GetComponent<SwordSlicer>();
        lame.transform.localScale = origine.transform.lossyScale;
        lame.gameObject.SetActive(true);
        Vector3 centre = fruit.GetComponent<Renderer>().bounds.center;
        Orienter(lame, Vector3.up, Vector3.right);
        lame.transform.position += centre + Vector3.left * 0.35f - (lame.startSlicePoint.position + lame.endSlicePoint.position) / 2f;
        yield return null;
        Vector3 taille = lame.GetComponentInChildren<Renderer>().bounds.size;
        CapturerDepuis("galerie_sabre.png", centre, new Vector3(0f, 0.1f, -1.6f));
        Verifier("Galerie : sabre à la bonne taille", Mathf.Max(taille.x, taille.y, taille.z) > 0.8f && Mathf.Min(taille.x, taille.y, taille.z) > 0.01f, $"{taille.x * 100f:0} x {taille.y * 100f:0} x {taille.z * 100f:0} cm");

        Orienter(lame, Vector3.forward, Vector3.right);
        yield return Frapper(lame, centre + Vector3.left * 0.5f, Vector3.right, _ => 6f, 1f, () => fruit == null);
        Verifier("Galerie : le sabre coupe", fruit == null, "tranchant à 6 m/s sur la pomme exposée");
        CapturerDepuis("galerie_coupe.png", centre, new Vector3(0f, 0.1f, -1.6f));
        lame.gameObject.SetActive(false);
        yield return new WaitForSeconds(2f);
        var modele = Pomme();
        Verifier("Galerie : l'objet coupé revient sur son socle", modele != null, $"pomme={modele != null}");

        // Deux objets dans le même geste : aucun ne vient de la réserve, le sabre ne doit pas les confondre.
        // À 10 m/s, la lame a quitté le second avant la fin des 0,15 s pendant lesquelles le premier est ignoré.
        if (modele != null)
        {
            Vector3 haut = centre + Vector3.up * 1.2f;
            var a = Instantiate(modele.gameObject, haut, Quaternion.identity);
            var b = Instantiate(modele.gameObject, haut + Vector3.right * 0.55f, Quaternion.identity);
            lame.gameObject.SetActive(true);
            yield return null;
            yield return Frapper(lame, a.GetComponent<Renderer>().bounds.center + Vector3.left * 0.5f, Vector3.right, _ => 10f, 0.25f, () => a == null && b == null);
            Verifier("Galerie : deux objets coupés d'un même geste", a == null && b == null, $"premier {(a == null ? "coupé" : "entier")}, second {(b == null ? "coupé" : "entier")}, à 55 cm l'un de l'autre et à 10 m/s");
            if (a != null) Destroy(a);
            if (b != null) Destroy(b);
        }
        Destroy(lame.gameObject);
        Time.captureDeltaTime = 0f;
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

        Orienter(s, Vector3.forward, geste);
        Vector3 milieu = (s.startSlicePoint.position + s.endSlicePoint.position) / 2f - s.transform.position;
        float course = rayon * 2f;
        s.transform.position = passage - milieu - geste * course;
        s.GetComponent<GesteLame>().enabled = false;          // la mise en place n'est pas un geste
        s.GetComponent<GesteLame>().enabled = true;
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

    // Lame le long de « axe », tranchant tourné vers « tranchant »
    static void Orienter(SwordSlicer s, Vector3 axe, Vector3 tranchant)
    {
        s.transform.rotation = Quaternion.FromToRotation(s.endSlicePoint.position - s.startSlicePoint.position, axe) * s.transform.rotation;
        var g = s.GetComponent<GesteLame>();
        s.transform.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(g.Tranchant, Vector3.ProjectOnPlane(tranchant, axe), axe), axe) * s.transform.rotation;
    }

    // Coup en ligne droite, vitesse donnée au cours du temps, jusqu'à ce que « fini » soit vrai ou que la durée soit passée
    IEnumerator Frapper(SwordSlicer s, Vector3 depart, Vector3 geste, Func<float, float> vitesse, float duree, Func<bool> fini)
    {
        Vector3 milieu = (s.startSlicePoint.position + s.endSlicePoint.position) / 2f - s.transform.position;
        s.transform.position = depart - milieu;
        s.GetComponent<GesteLame>().enabled = false;
        s.GetComponent<GesteLame>().enabled = true;
        yield return null;
        for (float t = 0f; t < duree && !fini(); t += Time.deltaTime)
        {
            s.transform.position += geste * (vitesse(t) * Time.deltaTime);
            yield return null;
        }
    }

    // 8 ter. Que devient l'objet touché ? Tranchant, dos, plat, coup faible, fruit pris puis coupé ou lancé, bombe
    IEnumerator TesterContacts(SwordSlicer s, GameObject pomme, Vector3 centre)
    {
        var reg = ReglagesSabre.Actifs;
        var prises = s.GetComponent<FruitsSurLame>();
        var trainee = s.GetComponent<TraineeLame>();
        var son = s.GetComponent<SwordSwingSound>();
        Vector3 dir = Vector3.right, loin = Vector3.down * 20f;
        float vPomme = PhysiqueCoupe.VitesseDeCoupe(reg, reg.Trouver(pomme));

        GameObject Poser(GameObject prefab)
        {
            foreach (var m in FindObjectsByType<MorceauFruit>(FindObjectsSortMode.None)) ReserveObjets.Rendre(m.gameObject);
            var o = ReserveObjets.Prendre(prefab, centre, Quaternion.Euler(20, 35, 10));
            o.GetComponent<Rigidbody>().useGravity = false;   // immobile devant la lame : on ne teste que le contact
            return o;
        }

        // Tranchant, dos et plat, à la même vitesse
        foreach (var (nom, tranchant, coupeVoulue) in new[] { ("tranchant", dir, true), ("dos", -dir, false), ("plat", Vector3.up, false) })
        {
            var f = Poser(pomme);
            int s0 = gm.Score;
            Orienter(s, Vector3.forward, tranchant);
            yield return Frapper(s, centre - dir * 0.6f, dir, _ => 6f, 0.17f, () => !f.activeSelf);
            var rb = f.GetComponent<Rigidbody>();
            float v = f.activeSelf ? Vector3.Dot(rb.linearVelocity, dir) : 0f;
            Verifier($"Coup à 6 m/s, {nom}", coupeVoulue ? !f.activeSelf && gm.Score == s0 + 1 : f.activeSelf && gm.Score == s0 && v > 2.5f && v < 6.5f,
                     $"{(f.activeSelf ? $"renvoyé à {v:0.0} m/s" : "coupé")}, score +{gm.Score - s0}, traînée {trainee.Force:0.00}, souffle volume {son.Volume:0.00} hauteur {son.Hauteur:0.00}");
            s.transform.position = loin;
            if (f.activeSelf) ReserveObjets.Rendre(f);
            yield return null;
        }

        // Coup faible : la lame reste prise dans le fruit, sans point ; puis accélération franche : coupé
        {
            var f = Poser(pomme);
            var o = f.GetComponent<ObjetLance>();
            int s0 = gm.Score;
            Orienter(s, Vector3.forward, dir);
            yield return Frapper(s, centre - dir * 0.4f, dir, _ => vPomme * 0.75f, 1f, () => o.Coince);
            bool pris = o.Coince;
            float entame = prises.Entame(o);
            yield return Frapper0(s, dir, _ => vPomme * 0.75f, 0.3f, () => false);
            Verifier("Coup faible : fruit pris sur la lame", pris && o.Coince && gm.Score == s0, $"{vPomme * 0.75f:0.0} m/s pour {vPomme:0.0} nécessaires : entamé à {entame * 100f:0} %, score inchangé = {gm.Score == s0}");
            Verifier("Entaille visible sur le fruit pris", f.TryGetComponent(out Entaille ent) && ent.Ouverte && !f.GetComponent<Renderer>().enabled, "moitiés entrouvertes à la place du fruit entier");
            Capturer("contact_pris.png", f.transform.position);
            CapturerDepuis("contact_pris_a.png", f.transform.position, new Vector3(-0.8f, 0.25f, -0.35f));
            CapturerDepuis("contact_pris_b.png", f.transform.position, new Vector3(0.1f, 0.6f, -0.7f));
            CapturerDepuis("contact_pris_c.png", f.transform.position, new Vector3(0.8f, 0.2f, 0.3f));
            yield return new WaitForSeconds(0.1f);
            Verifier("Fruit pris : pas de durée de vie", f.activeSelf && o.Coince, $"toujours sur la lame = {o.Coince}");
            yield return Frapper0(s, dir, t => Mathf.Min(14f, vPomme * 0.75f + 220f * t), 0.25f, () => !f.activeSelf);
            Verifier("Fruit pris puis forte accélération : coupé", !f.activeSelf && gm.Score == s0 + 1, $"entamé à {prises.Entame(o) * 100f:0} %, actif={f.activeSelf}, score +{gm.Score - s0}");
            s.transform.position = loin;
            if (f.activeSelf) ReserveObjets.Rendre(f);
            yield return null;
        }

        // Fruit pris, puis coup sec en arrière : il quitte la lame et part dans le sens où elle allait
        {
            var f = Poser(pomme);
            var o = f.GetComponent<ObjetLance>();
            var rb = f.GetComponent<Rigidbody>();
            int s0 = gm.Score;
            Orienter(s, Vector3.forward, dir);
            yield return Frapper(s, centre - dir * 0.4f, dir, _ => vPomme * 0.75f, 1f, () => o.Coince);
            bool pris = o.Coince;
            yield return Frapper0(s, dir, t => vPomme * 0.75f + 25f * t, 0.12f, () => false);
            yield return Frapper0(s, dir, t => 5.5f - 180f * t, 0.05f, () => !o.Coince);
            float v = Vector3.Dot(rb.linearVelocity, dir);
            Verifier("Fruit pris puis arrêt sec : lancé", pris && !o.Coince && f.activeSelf && v > 1f && gm.Score == s0, $"parti à {v:0.0} m/s, score inchangé = {gm.Score == s0}");
            Verifier("Fruit lancé : pas de rotation au hasard", rb.angularVelocity.magnitude < 0.2f, $"{rb.angularVelocity.magnitude * Mathf.Rad2Deg:0}° par seconde, pour une lame qui avance sans tourner");
            s.transform.position = loin;
            if (f.activeSelf) ReserveObjets.Rendre(f);
            yield return null;
        }

        // Fruit pris au moment où la partie s'arrête : rendu à la réserve, plus rien sur la lame
        {
            var f = Poser(pomme);
            var o = f.GetComponent<ObjetLance>();
            Orienter(s, Vector3.forward, dir);
            yield return Frapper(s, centre - dir * 0.4f, dir, _ => vPomme * 0.75f, 1f, () => o.Coince);
            bool pris = o.Coince;
            ReserveObjets.Rendre(f);
            yield return null;
            Verifier("Fruit pris puis rendu à la réserve", pris && prises.Nombre == 0 && !f.activeSelf, $"fruits sur la lame = {prises.Nombre}");
            s.transform.position = loin;
            yield return null;
        }

        // Bombe : le plat la renvoie, le tranchant la fait exploser
        foreach (var (nom, tranchant, explose) in new[] { ("plat", Vector3.up, false), ("tranchant", dir, true) })
        {
            gm.AddScore(10);
            int s0 = gm.Score;
            var b = Poser(lanceur.bombPrefab);
            Orienter(s, Vector3.forward, tranchant);
            yield return Frapper(s, centre - dir * 0.6f, dir, _ => 6f, 0.17f, () => !b.activeSelf);
            Verifier($"Bombe touchée par le {nom}", explose ? !b.activeSelf && gm.Score == s0 - s.bombPenalty : b.activeSelf && gm.Score == s0, $"active={b.activeSelf}, score {gm.Score - s0:+0;-0;0}");
            s.transform.position = loin;
            if (b.activeSelf) ReserveObjets.Rendre(b);
            yield return null;
        }

        // Fruit touché près de la main : la garde est déjà dans sa zone de contact, le coup doit compter quand même
        var cacahuete = lanceur.fruitPrefabs.FirstOrDefault(p => p.name.Contains("Cacahuete"));
        foreach (var (modele, vitesse) in new[] { (pomme, 6f), (cacahuete != null ? cacahuete : pomme, 1.2f) })
        {
            float demi = Vector3.Distance(s.startSlicePoint.position, s.endSlicePoint.position) / 2f;
            int comptes = 0;
            for (int k = 0; k < 8; k++)
            {
                var f = Poser(modele);
                var o = f.GetComponent<ObjetLance>();
                var rb = f.GetComponent<Rigidbody>();
                bool Vu() => !f.activeSelf || o.Coince || rb.linearVelocity.sqrMagnitude > 0.01f;
                Orienter(s, Vector3.forward, dir);
                // Centre du fruit à 4 cm de la garde ; départ décalé d'un centimètre à chaque essai
                yield return Frapper(s, centre + Vector3.forward * (demi - 0.04f) - dir * (0.5f + k * 0.01f), dir, _ => vitesse, 1f / vitesse, Vu);
                if (Vu()) comptes++;
                s.transform.position = loin;
                if (f.activeSelf) ReserveObjets.Rendre(f);
                yield return null;
            }
            Verifier($"Fruit touché près de la garde ({modele.name}, {vitesse:0.0} m/s)", comptes == 8, $"{comptes} coups sur 8 ont compté");
        }

        // Trois fruits déjà sur la lame : le quatrième ne peut plus être pris, il rebondit au lieu d'être traversé
        {
            var f = Poser(pomme);
            var o = f.GetComponent<ObjetLance>();
            var rb = f.GetComponent<Rigidbody>();
            float v = vPomme * 0.75f;
            Orienter(s, Vector3.forward, dir);
            yield return Frapper(s, centre - dir * 0.5f, dir, _ => v, 0.06f, () => false);       // lame lancée, encore loin du fruit
            var pris = new List<GameObject>();
            for (int k = 0; k < 3; k++)                  // vers la pointe, à 42 cm du quatrième : sinon ils le poussent avant la lame
            {
                pris.Add(ReserveObjets.Prendre(pomme, centre + Vector3.forward * 0.42f - dir * 0.6f, Quaternion.identity));
                prises.Prendre(pris[k].GetComponent<ObjetLance>(), s.GetComponent<GesteLame>(), s.endSlicePoint.position, 0.3f, reg.Trouver(pomme));
            }
            int avant = prises.Nombre;
            yield return Frapper0(s, dir, _ => v, 0.4f, () => o.Coince || rb.linearVelocity.sqrMagnitude > 0.01f);
            Verifier("Quatrième fruit sur une lame pleine", avant == 3 && !o.Coince && Vector3.Dot(rb.linearVelocity, dir) > 0.5f, $"{avant} fruits pris, le quatrième {(o.Coince ? "aussi" : $"part à {Vector3.Dot(rb.linearVelocity, dir):0.0} m/s, après {Vector3.Dot(f.transform.position - centre, dir) * 100f:0} cm sans choc")}");
            s.transform.position = loin;
            foreach (var p in pris) if (p.activeSelf) ReserveObjets.Rendre(p);
            if (f.activeSelf) ReserveObjets.Rendre(f);
            yield return null;
        }

        // Saut de position (rotation par crans, téléportation) : ce n'est pas un coup de sabre
        {
            var f = Poser(pomme);
            Orienter(s, Vector3.forward, dir);
            yield return Frapper(s, centre - dir * 1.5f, dir, _ => 0f, 0.05f, () => false);
            s.transform.position += dir * 3f;
            yield return null;
            yield return null;
            Verifier("Rotation par crans ou téléportation", f.activeSelf && trainee.Force < 0.01f, $"fruit intact={f.activeSelf}, traînée {trainee.Force:0.00}");
            s.transform.position = loin;
            ReserveObjets.Rendre(f);
        }

        // Vues : éclat de la coupe et feu selon la vitesse, puis traînée sur un vrai arc de cercle
        yield return new WaitForSeconds(3.5f);
        foreach (var modele in new[] { pomme, lanceur.fruitPrefabs[Mathf.Min(4, lanceur.fruitPrefabs.Length - 1)] })
            foreach (float v in new[] { 2f, 4f, 6f, 8f, 12f })
            {
                foreach (var m in FindObjectsByType<MorceauFruit>(FindObjectsSortMode.None)) ReserveObjets.Rendre(m.gameObject);
                var f = ReserveObjets.Prendre(modele, centre, Quaternion.identity);
                Orienter(s, new Vector3(0.2f, -0.35f, 1f).normalized, dir);
                s.SliceObject(f, centre + Vector3.up * 0.01f, v);        // pas pile au centre : le plan y passerait par des sommets du modèle
                foreach (var m in FindObjectsByType<MorceauFruit>(FindObjectsSortMode.None))
                {
                    m.Corps.isKinematic = true;
                    bool haut = m.GetComponent<MeshFilter>().sharedMesh.bounds.center.y > modele.GetComponent<MeshFilter>().sharedMesh.bounds.center.y;
                    m.transform.SetPositionAndRotation(centre + new Vector3(haut ? 0.2f : -0.2f, 0f, 0f), Quaternion.Euler(haut ? 60 : -60, 0, 0));
                }
                yield return new WaitForSeconds(0.45f);
                Capturer($"eclat_{modele.name}_{v:00}.png", centre);
                yield return new WaitForSeconds(3f);
            }
        foreach (var m in FindObjectsByType<MorceauFruit>(FindObjectsSortMode.None)) ReserveObjets.Rendre(m.gameObject);
        Vector2 seuils = ReglagesSabre.Actifs.vitesseTrainee;       // essais autour du réglage : rien sous x, de plus en plus fort jusqu'à y
        foreach (float vPointe in new[] { seuils.x * 0.5f, seuils.x * 0.85f, Mathf.Lerp(seuils.x, seuils.y, 0.15f), Mathf.Lerp(seuils.x, seuils.y, 0.5f), seuils.y })
        {
            // Poignée fixe, la lame tourne autour : la pointe est à 0,86 m de la main
            Vector3 main = centre + new Vector3(0f, -0.5f, 0.25f);
            s.GetComponent<GesteLame>().enabled = false;
            s.GetComponent<GesteLame>().enabled = true;
            float angle = 60f;
            while (angle > -30f)
            {
                Vector3 axe = Quaternion.Euler(0, 0, angle) * Vector3.up;
                Orienter(s, axe, Quaternion.Euler(0, 0, -90) * axe);
                s.transform.position += main - s.startSlicePoint.position;
                angle -= vPointe / 0.86f * Mathf.Rad2Deg * Time.deltaTime;
                yield return null;
            }
            Capturer($"trainee_{vPointe:00}.png", centre);
            Verifier($"Traînée à {vPointe:0} m/s", vPointe < seuils.x ? trainee.Force <= 0f && son.Volume <= 0f : trainee.Force > 0.05f && son.Volume > 0f, $"intensité {trainee.Force:0.00}, souffle volume {son.Volume:0.00} hauteur {son.Hauteur:0.00}");
        }
        s.transform.position = loin;
        yield return null;
        Time.captureDeltaTime = 0f;
    }

    // Continue le coup sans remettre la mesure du geste à zéro
    IEnumerator Frapper0(SwordSlicer s, Vector3 geste, Func<float, float> vitesse, float duree, Func<bool> fini)
    {
        for (float t = 0f; t < duree && !fini(); t += Time.deltaTime)
        {
            s.transform.position += geste * (vitesse(t) * Time.deltaTime);
            yield return null;
        }
    }

    // Joueur loin du centre de sa zone de jeu et tourné : la tête doit revenir au départ, face aux menus
    void TesterDepart()
    {
        var depart = FindFirstObjectByType<DepartJoueur>();
        if (depart == null) { Verifier("Départ du joueur", false, "composant absent du rig"); return; }
        Transform rig = depart.transform, tete = depart.GetComponent<Unity.XR.CoreUtils.XROrigin>().Camera.transform;
        Vector3 p0 = rig.position, l0 = tete.localPosition;
        Quaternion r0 = rig.rotation, lr0 = tete.localRotation;
        tete.localPosition = new Vector3(3.2f, 0.1f, -2.4f);
        tete.localRotation = Quaternion.Euler(15f, 140f, 5f);
        float hauteur = tete.position.y;
        depart.Placer();
        Vector3 e = tete.position - p0; e.y = 0f;
        float a = Vector3.Angle(Vector3.ProjectOnPlane(tete.forward, Vector3.up), r0 * Vector3.forward);
        Verifier("Départ du joueur (4 m à côté, tourné de 140°)", e.magnitude < 0.01f && a < 1f && Mathf.Abs(tete.position.y - hauteur) < 0.01f, $"écart {e.magnitude * 100f:0.0} cm, angle {a:0.0}°, hauteur inchangée");
        rig.SetPositionAndRotation(p0, r0);
        tete.localPosition = l0;
        tete.localRotation = lr0;
    }

    // Un fruit lancé avance à chaque image, même si les images du casque n'ont pas toutes la même durée
    IEnumerator TesterCadence(GameObject modele, Vector3 centre)
    {
        float avant = Time.fixedDeltaTime;
        var cadence = FindFirstObjectByType<CadencePhysique>();
        cadence.imagesParSeconde = 72f;                       // pas de casque pendant les tests
        for (int i = 0; i < 5; i++) yield return null;
        // Pire départ possible : le calcul tombe juste à la limite entre deux images
        Time.captureDeltaTime = Mathf.Max(0.001f, 1.02f / 72f - (Time.time - Time.fixedTime));
        yield return null;
        var hasard = new System.Random(1);
        void ProchaineImage() => Time.captureDeltaTime = 1f / 72f + ((float)hasard.NextDouble() - 0.5f) * 0.003f;   // à 1,5 ms près, comme mesuré sur le Quest
        for (int i = 0; i < 100; i++) { ProchaineImage(); yield return null; }

        var fruit = ReserveObjets.Prendre(modele, centre, Quaternion.identity);
        fruit.GetComponent<Rigidbody>().linearVelocity = new Vector3(0.5f, 6f, 0f);
        int images = 0, figees = 0;
        for (; images < 90; images++)
        {
            Vector3 place = fruit.transform.position;
            ProchaineImage();
            yield return null;
            if (fruit.transform.position == place) figees++;
        }
        Verifier("Fruit lancé : il avance à chaque image", figees == 0, $"{figees} image(s) sur {images} sans mouvement, {1f / Time.fixedDeltaTime:0} calculs de physique par seconde");
        ReserveObjets.Rendre(fruit);
        cadence.imagesParSeconde = 0f;
        Time.fixedDeltaTime = avant;
        Time.captureDeltaTime = 1f / 72f;
    }

    // Entrée du fruit START : un halo qui s'éteint, au lieu d'un éclair qui disparaît d'un coup, et pas d'anneaux
    IEnumerator TesterApparition(Vector3 centre)
    {
        var start = Instantiate(gm.startFruitPrefab, centre, Quaternion.identity);
        var bloc = new MaterialPropertyBlock();
        int anneaux = 0;
        float premier = -1f, dernier = -1f;                   // force du halo sur sa première et sa dernière image
        for (float t = 0f; t < 1.5f; t += Time.deltaTime)
        {
            anneaux = Mathf.Max(anneaux, FindObjectsByType<LineRenderer>(FindObjectsSortMode.None).Count(l => l.transform.parent != null && l.transform.parent.name == "FX_Apparition_Start"));
            var halo = GameObject.Find("FX_Apparition_Start/Eclat");
            if (halo != null)
            {
                halo.GetComponent<Renderer>().GetPropertyBlock(bloc);
                dernier = bloc.HasColor("_Tint") ? bloc.GetColor("_Tint").maxColorComponent : 1f;   // rien d'écrit : le blanc du matériau
                if (premier < 0f) premier = dernier;
            }
            yield return null;
        }
        Verifier("START : un halo qui s'éteint, sans anneaux", anneaux == 0 && premier > 0.5f && dernier < 0.1f, $"{anneaux} anneau(x), halo de {premier:0.00} à {dernier:0.00}");
        Destroy(start);
    }

    // Le bouton A de la manette droite remet START : il ne doit pas faire sauter le joueur
    IEnumerator TesterBoutonA()
    {
        Transform joueur = FindFirstObjectByType<DepartJoueur>().transform;
        var manette = InputSystem.AddDevice<XRSimulatedController>();
        InputSystem.SetDeviceUsage(manette, UnityEngine.InputSystem.CommonUsages.RightHand);
        yield return null;
        float sol = joueur.position.y, haut = sol;
        bool lu = false;
        for (float t = 0f; t < 1.5f; t += Time.deltaTime)
        {
            InputSystem.QueueStateEvent(manette, new XRSimulatedControllerState().WithButton(ControllerButton.PrimaryButton, t < 0.3f));
            yield return null;
            lu |= manette.primaryButton.isPressed;
            haut = Mathf.Max(haut, joueur.position.y);
        }
        Verifier("Bouton A : le joueur reste au sol", lu && haut - sol < 0.05f, $"monté de {(haut - sol) * 100f:0} cm, bouton lu = {lu}");
        InputSystem.RemoveDevice(manette);
        yield return null;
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

    void CapturerDepuis(string nom, Vector3 cible, Vector3 ecart)
    {
        Vector3 avant = cam.transform.position;
        cam.transform.position = cible + ecart;
        Capturer(nom, cible);
        cam.transform.position = avant;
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
        remettreScores();
        rapport.AppendLine($"Total : {Echecs} échec(s)");
        string dossier = string.IsNullOrEmpty(DossierCaptures) ? Application.persistentDataPath : DossierCaptures;
        File.WriteAllText(Path.Combine(dossier, "tests_resultats.txt"), rapport.ToString());
        Debug.Log($"[TEST] TERMINE : {Echecs} échec(s)");
        Termine = true;
    }
}
