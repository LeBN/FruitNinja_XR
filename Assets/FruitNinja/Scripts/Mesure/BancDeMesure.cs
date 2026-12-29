using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

/// <summary>
/// Banc de mesure automatique, identique en Part 1 et en Part 2 : joue seul plusieurs parties
/// (difficulté Normal, graine aléatoire fixe), coupe les fruits au sommet de leur trajectoire et une
/// bombe sur trois, revient au menu entre les parties, et enregistre chaque image dans un CSV.
///
/// Démarrage : fichier « banc.txt » dans Application.persistentDataPath (posé par adb sur le Quest),
/// ou argument « -banc » sur PC. Contenu (clé=valeur, une par ligne, tout est optionnel) :
///   etiquette=P1        nom de la version mesurée
///   parties=3           nombre de parties
///   scene=Game          scène de jeu (défaut : celle du décor par défaut de la plateforme)
///   graine=1234         graine aléatoire
///   profil=1            enregistre deux fenêtres du Profiler (.raw) : chargement et partie 2
///
/// Les mesures sont stockées dans des tableaux préalloués : le banc n'alloue rien pendant les parties.
/// </summary>
public class BancDeMesure : MonoBehaviour
{
    struct Image
    {
        public float t, dt, cpu, cpuRendu, gpu, attente, scripts, gcTemps, instancier, physique;
        public byte phase;
        public int allocOctets, allocNombre, collectes;
        public float memTotale, memGc, memGcReservee, memGfx, memTextures, memMaillages;
        public int maillages, objets, appels, lots, setpass, triangles, sommets;
        public int lancesActifs, lancesInactifs, lancesCrees, lancesDetruits, lancesReutilises;
        public int fxActifs, fxInactifs, fxCrees, fxDetruits, fxReutilises;
        public int pasPhysique;
    }

    const int MaxImages = 60000;
    static readonly string[] NomsPhases = { "demarrage", "chargement", "preparation", "partie", "fin", "menu" };
    const byte Demarrage = 0, Chargement = 1, Preparation = 2, Partie = 3, Fin = 4, Menu = 5;

    public static bool Actif { get; private set; }

    readonly Image[] images = new Image[MaxImages];
    int nb;
    byte phase = Demarrage;
    int numeroPartie;
    readonly Collider[] tampon = new Collider[128];
    readonly FrameTiming[] timings = new FrameTiming[1];
    readonly List<string> evenements = new List<string>(64);
    int bombesVues;
    readonly HashSet<int> bombesEpargnees = new HashSet<int>();
    float t0;

    string etiquette = "P?";
    int parties = 3;
    string sceneJeu;
    int graine = 1234;
    bool profil;

    ProfilerRecorder rScripts, rGcTemps, rInst, rPhys, rTot, rGc, rGcRes, rGfx, rTex, rMesh, rMeshNb, rObj, rAlloc, rAllocNb, rDraw, rBatch, rSetPass, rTri, rVert;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Verifier()
    {
        string fichier = Path.Combine(Application.persistentDataPath, "banc.txt");
        bool argument = Array.IndexOf(Environment.GetCommandLineArgs(), "-banc") >= 0;
        if (!File.Exists(fichier) && !argument) return;
        var go = new GameObject("BancDeMesure");
        DontDestroyOnLoad(go);
        // Console d'erreurs des builds Development : une fois ouverte, elle alloue à chaque image et fausse la mesure du GC
        Debug.developerConsoleEnabled = false;
        var banc = go.AddComponent<BancDeMesure>();
        if (File.Exists(fichier))
        {
            banc.LireReglages(File.ReadAllLines(fichier));
            File.Delete(fichier);   // une seule exécution par fichier déposé
        }
        Actif = true;
    }

    void LireReglages(string[] lignes)
    {
        foreach (var l in lignes)
        {
            int i = l.IndexOf('=');
            if (i <= 0) continue;
            string k = l.Substring(0, i).Trim(), v = l.Substring(i + 1).Trim();
            switch (k)
            {
                case "etiquette": etiquette = v; break;
                case "parties": int.TryParse(v, out parties); break;
                case "scene": sceneJeu = v; break;
                case "graine": int.TryParse(v, out graine); break;
                case "profil": profil = v == "1"; break;
            }
        }
    }

    Action remettreScores;

    void Start()
    {
        remettreScores = Classement.MettreDeCote();
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "-bancEtiquette") etiquette = args[i + 1];
            else if (args[i] == "-bancScene") sceneJeu = args[i + 1];
            else if (args[i] == "-bancParties") int.TryParse(args[i + 1], out parties);
        if (string.IsNullOrEmpty(sceneJeu)) sceneJeu = Decor.Jeu;

        // Temps de travail réel (ns) : scripts, ramasse-miettes, instanciation, physique
        rScripts = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "BehaviourUpdate");
        rGcTemps = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Collect");
        rInst = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "Instantiate");
        rPhys = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics.Simulate");
        rTot = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
        rGc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Used Memory");
        rGcRes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Reserved Memory");
        rGfx = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory");
        rTex = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Texture Memory");
        rMesh = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Mesh Memory");
        rMeshNb = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Mesh Count");
        rObj = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Object Count");
        rAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        rAllocNb = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count");
        rDraw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        rBatch = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
        rSetPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        rTri = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        rVert = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");

        // Sans casque (éditeur, PC sans VR), la cadence n'est pas limitée : on la cale sur 90 images/s comme un casque
        if (!UnityEngine.XR.XRSettings.enabled || !UnityEngine.XR.XRSettings.isDeviceActive)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 90;
        }

        t0 = Time.realtimeSinceStartup;
        Evenement($"debut etiquette={etiquette} plateforme={Application.platform} scene={sceneJeu} parties={parties} graine={graine}");
        Debug.Log($"[Banc] début : {etiquette}, {Application.platform}, scène {sceneJeu}, {parties} parties");
        StartCoroutine(Scenario());
    }

    void Evenement(string texte) => evenements.Add($"{Time.realtimeSinceStartup - t0:0.000};{texte}");

    IEnumerator Charger(string scene, byte phaseChargement)
    {
        phase = phaseChargement;
        float debut = Time.realtimeSinceStartup;
        var op = SceneManager.LoadSceneAsync(scene);
        while (!op.isDone) yield return null;
        Evenement($"scene_chargee {scene} duree={Time.realtimeSinceStartup - debut:0.000}");
    }

    IEnumerator Scenario()
    {
        yield return new WaitForSeconds(2f);
        for (numeroPartie = 1; numeroPartie <= parties; numeroPartie++)
        {
            bool profilChargement = profil && numeroPartie == 1;
            if (profilChargement) DemarrerProfil("chargement");
            yield return Charger(sceneJeu, Chargement);
            phase = Preparation;
            yield return new WaitForSeconds(3f);
            if (profilChargement) ArreterProfil();

            // Difficulté Normal, comme un joueur qui coupe la pomme
            UnityEngine.Random.InitState(graine + numeroPartie);
            var selecteur = FindFirstObjectByType<DifficultySelector>();
            DifficultyFruit normal = null;
            foreach (var f in FindObjectsByType<DifficultyFruit>(FindObjectsSortMode.None))
                if (f.difficulty == Difficulty.Normal) normal = f;
            if (selecteur == null || normal == null) { Evenement("erreur menu_difficulte_introuvable"); break; }
            bombesEpargnees.Clear();
            normal.OnSliced();
            yield return new WaitForSeconds(2.5f);

            // Sabre : il peut être inactif sans casque (manettes non suivies) ; on relie alors le GameManager
            var sabre = FindFirstObjectByType<SwordSlicer>(FindObjectsInactive.Include);
            if (sabre == null) { Evenement("erreur sabre_introuvable"); break; }
            if (sabre.gameManager == null)
            {
                var gm = FindFirstObjectByType<GameManager>();
                if (gm != null) sabre.gameManager = gm.gameObject;
            }
            GameObject start = null;
            for (float attente = 0f; attente < 5f && start == null; attente += Time.deltaTime)
            {
                start = GameObject.FindWithTag("StartButton");
                if (start == null) yield return null;
            }
            if (start == null) { Evenement("erreur start_introuvable"); break; }
            Statistiques.ReinitialiserPics();
            sabre.SliceObject(start, start.transform.position);
            // Destroy n'agit qu'en fin d'image : on attend que le fruit START ait vraiment disparu
            for (float attente = 0f; attente < 3f && GameObject.FindWithTag("StartButton") != null; attente += Time.deltaTime)
                yield return null;
            phase = Partie;
            Evenement($"partie_{numeroPartie} debut");
            float debutPartie = Time.realtimeSinceStartup;
            bool profilPartie = profil && numeroPartie == 2;
            bool profilEnCours = false;

            // La partie se termine quand le fruit START réapparaît (fin du chrono)
            while (GameObject.FindWithTag("StartButton") == null && Time.realtimeSinceStartup - debutPartie < 600f)
            {
                if (profilPartie && !profilEnCours && Time.realtimeSinceStartup - debutPartie > 15f) { DemarrerProfil("partie"); profilEnCours = true; }
                if (profilEnCours && Time.realtimeSinceStartup - debutPartie > 30f) { ArreterProfil(); profilEnCours = false; profilPartie = false; }
                Couper(sabre);
                yield return null;
            }
            if (profilEnCours) ArreterProfil();
            Evenement($"partie_{numeroPartie} fin duree={Time.realtimeSinceStartup - debutPartie:0.0} pic_lances={Statistiques.PicActifs[0]} pic_fx={Statistiques.PicActifs[1]}");
            phase = Fin;
            yield return new WaitForSeconds(3f);

            if (numeroPartie < parties)
            {
                yield return Charger(Decor.Menu, Menu);
                yield return new WaitForSeconds(3f);
            }
        }
        Evenement("termine");
        Ecrire();
        Actif = false;
        yield return new WaitForSeconds(1f);
        Application.Quit();
    }

    // Coupe sans allocation : recherche physique dans un tampon préalloué
    void Couper(SwordSlicer sabre)
    {
        Vector3 centre = sabre.transform.position;
        int n = Physics.OverlapSphereNonAlloc(centre, 12f, tampon, sabre.sliceableLayer, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            var c = tampon[i];
            if (c == null) continue;
            var go = c.gameObject;
            if (!go.activeInHierarchy) continue;
            // Comme le jeu : tout ce qui est sur la couche « coupable » (les fruits n'ont pas de tag), sauf le START
            if (go.CompareTag("StartButton")) continue;
            bool bombe = go.CompareTag("Bomb");
            var rb = c.attachedRigidbody;
            if (rb == null || rb.isKinematic || rb.linearVelocity.y > 0f) continue;   // au sommet de la trajectoire
            if (bombe)
            {
                // Une bombe sur trois est coupée ; la décision est prise une seule fois par bombe
                // Numéro du lancer, pas de l'instance : la réserve ressort les mêmes instances
                int id = go.TryGetComponent(out ObjetLance ol) ? ol.NumeroLancer : go.GetInstanceID();
                if (bombesEpargnees.Contains(id)) continue;
                if ((bombesVues++ % 3) != 0) { bombesEpargnees.Add(id); continue; }
            }
            sabre.SliceObject(go, go.transform.position);
        }
    }

    void DemarrerProfil(string nom)
    {
        if (!Debug.isDebugBuild) return;
        Profiler.logFile = Path.Combine(Application.persistentDataPath, $"banc_{etiquette}_{Plateforme}_{nom}");
        Profiler.enableBinaryLog = true;
        Profiler.enabled = true;
        Evenement($"profil_debut {nom}");
    }

    void ArreterProfil()
    {
        if (!Profiler.enabled) return;
        Profiler.enabled = false;
        Profiler.enableBinaryLog = false;
        Profiler.logFile = "";
        Evenement("profil_fin");
    }

    static string Plateforme => Application.platform == RuntimePlatform.Android ? "Quest" : Application.isEditor ? "Editeur" : "PC";

    static float Mo(ProfilerRecorder r) => r.Valid ? r.LastValue / 1048576f : -1f;
    static int Val(ProfilerRecorder r) => r.Valid ? (int)r.LastValue : -1;
    static float Ms(ProfilerRecorder r) => r.Valid ? r.LastValue / 1e6f : -1f;

    int pas;                                            // calculs de physique faits depuis l'image d'avant
    void FixedUpdate() => pas++;

    void LateUpdate()
    {
        int pasPhysique = pas;
        pas = 0;
        if (!Actif || nb >= MaxImages) return;
        FrameTimingManager.CaptureFrameTimings();
        bool ft = FrameTimingManager.GetLatestTimings(1, timings) > 0;
        ref var im = ref images[nb++];
        im.t = Time.realtimeSinceStartup - t0;
        im.dt = Time.unscaledDeltaTime * 1000f;
        im.cpu = ft ? (float)timings[0].cpuMainThreadFrameTime : -1f;
        im.cpuRendu = ft ? (float)timings[0].cpuRenderThreadFrameTime : -1f;
        im.gpu = ft ? (float)timings[0].gpuFrameTime : -1f;
        im.attente = ft ? (float)timings[0].cpuMainThreadPresentWaitTime : -1f;
        im.scripts = Ms(rScripts); im.gcTemps = Ms(rGcTemps); im.instancier = Ms(rInst); im.physique = Ms(rPhys);
        im.phase = phase;
        im.allocOctets = Val(rAlloc);
        im.allocNombre = Val(rAllocNb);
        im.collectes = GC.CollectionCount(0);
        im.memTotale = Mo(rTot); im.memGc = Mo(rGc); im.memGcReservee = Mo(rGcRes); im.memGfx = Mo(rGfx);
        im.memTextures = Mo(rTex); im.memMaillages = Mo(rMesh);
        im.maillages = Val(rMeshNb); im.objets = Val(rObj);
        im.appels = Val(rDraw); im.lots = Val(rBatch); im.setpass = Val(rSetPass); im.triangles = Val(rTri); im.sommets = Val(rVert);
        im.lancesActifs = Statistiques.Actifs[0]; im.lancesInactifs = Statistiques.Inactifs(Statistiques.Categorie.Lance);
        im.lancesCrees = Statistiques.Creations[0]; im.lancesDetruits = Statistiques.Destructions[0];
        im.lancesReutilises = Statistiques.Reutilisations(Statistiques.Categorie.Lance);
        im.fxActifs = Statistiques.Actifs[1]; im.fxInactifs = Statistiques.Inactifs(Statistiques.Categorie.Effet);
        im.fxCrees = Statistiques.Creations[1]; im.fxDetruits = Statistiques.Destructions[1];
        im.fxReutilises = Statistiques.Reutilisations(Statistiques.Categorie.Effet);
        im.pasPhysique = pasPhysique;
    }

    void Ecrire()
    {
        var ci = CultureInfo.InvariantCulture;
        string date = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string baseNom = Path.Combine(Application.persistentDataPath, $"banc_{etiquette}_{Plateforme}_{date}");
        var sb = new StringBuilder(nb * 220);
        sb.AppendLine("t;phase;partie;dt_ms;cpu_ms;cpu_rendu_ms;gpu_ms;attente_present_ms;scripts_ms;gc_collect_ms;instantiate_ms;physique_ms;gc_alloc_octets;gc_alloc_nombre;gc_collectes;mem_totale_mo;mem_gc_mo;mem_gc_reservee_mo;mem_gfx_mo;mem_textures_mo;mem_maillages_mo;maillages;objets;draw_calls;batches;setpass;triangles;sommets;lances_actifs;lances_inactifs;lances_crees;lances_detruits;lances_reutilises;fx_actifs;fx_inactifs;fx_crees;fx_detruits;fx_reutilises;pas_physique");
        int partie = 0;
        for (int i = 0; i < nb; i++)
        {
            ref var m = ref images[i];
            if (m.phase == Chargement && (i == 0 || images[i - 1].phase != Chargement)) partie++;
            sb.Append(m.t.ToString("0.000", ci)).Append(';').Append(NomsPhases[m.phase]).Append(';').Append(partie).Append(';')
              .Append(m.dt.ToString("0.00", ci)).Append(';').Append(m.cpu.ToString("0.00", ci)).Append(';').Append(m.cpuRendu.ToString("0.00", ci)).Append(';').Append(m.gpu.ToString("0.00", ci)).Append(';')
              .Append(m.attente.ToString("0.00", ci)).Append(';').Append(m.scripts.ToString("0.000", ci)).Append(';').Append(m.gcTemps.ToString("0.000", ci)).Append(';').Append(m.instancier.ToString("0.000", ci)).Append(';').Append(m.physique.ToString("0.000", ci)).Append(';')
              .Append(m.allocOctets).Append(';').Append(m.allocNombre).Append(';').Append(m.collectes).Append(';')
              .Append(m.memTotale.ToString("0.0", ci)).Append(';').Append(m.memGc.ToString("0.00", ci)).Append(';').Append(m.memGcReservee.ToString("0.00", ci)).Append(';')
              .Append(m.memGfx.ToString("0.0", ci)).Append(';').Append(m.memTextures.ToString("0.0", ci)).Append(';').Append(m.memMaillages.ToString("0.00", ci)).Append(';')
              .Append(m.maillages).Append(';').Append(m.objets).Append(';').Append(m.appels).Append(';').Append(m.lots).Append(';').Append(m.setpass).Append(';')
              .Append(m.triangles).Append(';').Append(m.sommets).Append(';')
              .Append(m.lancesActifs).Append(';').Append(m.lancesInactifs).Append(';').Append(m.lancesCrees).Append(';').Append(m.lancesDetruits).Append(';').Append(m.lancesReutilises).Append(';')
              .Append(m.fxActifs).Append(';').Append(m.fxInactifs).Append(';').Append(m.fxCrees).Append(';').Append(m.fxDetruits).Append(';').Append(m.fxReutilises).Append(';').Append(m.pasPhysique).AppendLine();
        }
        File.WriteAllText(baseNom + ".csv", sb.ToString());

        var meta = new StringBuilder();
        meta.AppendLine($"etiquette={etiquette}");
        meta.AppendLine($"plateforme={Plateforme} ({Application.platform})");
        meta.AppendLine($"unity={Application.unityVersion}");
        meta.AppendLine($"appareil={SystemInfo.deviceModel} ; {SystemInfo.deviceName}");
        meta.AppendLine($"cpu={SystemInfo.processorType} x{SystemInfo.processorCount}");
        meta.AppendLine($"gpu={SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize} Mo)");
        meta.AppendLine($"ram={SystemInfo.systemMemorySize} Mo");
        meta.AppendLine($"development={Debug.isDebugBuild}");
        meta.AppendLine($"ecran={Screen.width}x{Screen.height} rafraichissement={Screen.currentResolution.refreshRateRatio.value:0.##}");
        meta.AppendLine($"xr_actif={UnityEngine.XR.XRSettings.enabled} xr_appareil={UnityEngine.XR.XRSettings.loadedDeviceName} oeil={UnityEngine.XR.XRSettings.eyeTextureWidth}x{UnityEngine.XR.XRSettings.eyeTextureHeight} echelle={UnityEngine.XR.XRSettings.eyeTextureResolutionScale:0.##}");
        meta.AppendLine($"qualite={QualitySettings.names[QualitySettings.GetQualityLevel()]} vsync={QualitySettings.vSyncCount}");
        meta.AppendLine($"compteurs_valides=scripts:{rScripts.Valid} gc:{rGcTemps.Valid} instantiate:{rInst.Valid} physique:{rPhys.Valid} drawcalls:{rDraw.Valid} batches:{rBatch.Valid} setpass:{rSetPass.Valid} triangles:{rTri.Valid} memoire:{rTot.Valid}");
        meta.AppendLine($"scene={sceneJeu} parties={parties} graine={graine} images={nb}");
        foreach (var e in evenements) meta.AppendLine("evenement;" + e);
        File.WriteAllText(baseNom + ".txt", meta.ToString());
        Debug.Log($"[Banc] TERMINE {baseNom}.csv ({nb} images)");
    }

    void OnDestroy()
    {
        remettreScores?.Invoke();
        rScripts.Dispose(); rGcTemps.Dispose(); rInst.Dispose(); rPhys.Dispose(); rTot.Dispose(); rGc.Dispose(); rGcRes.Dispose(); rGfx.Dispose(); rTex.Dispose(); rMesh.Dispose(); rMeshNb.Dispose(); rObj.Dispose();
        rAlloc.Dispose(); rAllocNb.Dispose(); rDraw.Dispose(); rBatch.Dispose(); rSetPass.Dispose(); rTri.Dispose(); rVert.Dispose();
    }
}
