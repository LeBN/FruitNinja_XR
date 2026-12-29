using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.InputSystem;
using UnityEngine.XR;

public class GameManager : MonoBehaviour
{
    [Header("References")]
    public FruitSpawnerManager spawner;
    public GameObject startFruitPrefab;
    public Transform startFruitSpawnPoint;
    [Tooltip("Le fruit de départ apparaît à cette distance sous les yeux du joueur (m), entre 0,9 et 1,6 m du sol.")]
    public float startFruitBelowEyes = 0.35f;
    [Range(0f, 1f)] public float shineHapticAmplitude = 0.5f;
    public TextMeshProUGUI scoreText;
    public TextMeshProUGUI timerText;

    [Header("Game settings")]
    public float gameDuration = 60f;

    private bool gameStarted = false;
    private int score = 0;
    private float timeRemaining;
    private Coroutine timerCoroutine;

    [Header("High Score UI")]
    public TextMeshProUGUI highScoreText;

    [Header("Audio")]
    public GameMusicManager music;

    [Header("Séquence de départ")]
    [Tooltip("Texte \"Prêt ?\" affiché avant la partie (désactivé par défaut).")]
    public GameObject readyText;
    public float readyDuration = 1.2f;
    [Tooltip("Reflets lumineux des lames, lancés en même temps que le son.")]
    public BladeShine[] bladeShines;
    public AudioSource shineSource;
    public AudioClip shineClip;
    [Tooltip("Durée du balayage du reflet sur la lame (s).")]
    public float shineSweepDuration = 0.8f;

    private Coroutine startSequence;

    [Header("Difficulté")]
    [Tooltip("Le fruit de départ n'apparaît qu'après le choix d'une difficulté.")]
    public DifficultySelector difficultySelector;

    private bool difficultyChosen;

    /// <summary>Appelé par DifficultySelector quand un fruit de difficulté est coupé.</summary>
    public void OnDifficultyChosen(bool firstChoice)
    {
        difficultyChosen = true;
        if (firstChoice || GameObject.FindWithTag("StartButton") == null)
            RespawnStartFruit();
    }


    private void Start()
    {
        if (startFruitPrefab == null)
        {
            startFruitPrefab = Resources.Load<GameObject>("Fruit_Demarrage");
            if (startFruitPrefab == null)
                Debug.LogWarning("Impossible de trouver Fruit_Demarrage dans Resources.");
        }

        if (startFruitSpawnPoint == null)
        {
            GameObject found = GameObject.Find("PointApparition_FruitDemarrage");
            if (found != null)
                startFruitSpawnPoint = found.transform;
        }

        if (music == null)
            music = FindFirstObjectByType<GameMusicManager>();

        if (difficultySelector == null)
            difficultySelector = FindFirstObjectByType<DifficultySelector>();
        // Sans sélecteur de difficulté (ancienne scène), on garde le comportement d'origine.
        if (difficultySelector == null)
            difficultyChosen = true;

        UpdateScoreUI();
        UpdateTimerUI();
        UpdateHighScoreUI();

    }

    private bool boutonAAvant;

    void Update()
    {
        // Pas de fruit de départ tant qu'aucune difficulté n'est choisie, ni pendant la partie
        if (!difficultyChosen || gameStarted) return;

        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        {
            Debug.Log("Touche R pressée - Respawn StartFruit");
            RespawnStartFruit();
        }

        UnityEngine.XR.InputDevice rightHand = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        bool buttonPressed = false;
        if (rightHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out buttonPressed) && buttonPressed && !boutonAAvant)
        {
            RespawnStartFruit();        // à l'appui seulement : bouton maintenu, START serait recréé à chaque image
        }
        boutonAAvant = buttonPressed;
    }

    public void StartGame()
    {
        if (gameStarted || !difficultyChosen) return;
        gameStarted = true;

        if (difficultySelector != null)
            difficultySelector.SetMenuVisible(false);

        score = 0;
        UpdateScoreUI();

        timeRemaining = gameDuration;
        UpdateTimerUI();

        if (music != null)
            music.OnGameStart();

        if (startSequence != null)
            StopCoroutine(startSequence);
        startSequence = StartCoroutine(StartSequence());
    }

    // "Prêt ?" puis reflet sur les lames (synchronisé avec le son), puis la partie démarre.
    private IEnumerator StartSequence()
    {
        if (readyText != null)
            readyText.SetActive(true);

        yield return new WaitForSeconds(readyDuration);

        // Son du reflet joué en 3D sur chaque lame (sinon sur la source de la scène)
        bool sonSurLames = false;
        if (shineClip != null && bladeShines != null)
            foreach (var shine in bladeShines)
                if (shine != null)
                {
                    SonSpatial.Jouer(shineClip, shine.transform.position, 0.8f, 0f);
                    sonSurLames = true;
                }
        if (!sonSurLames && shineSource != null && shineClip != null)
            shineSource.PlayOneShot(shineClip);
        if (bladeShines != null)
            foreach (var shine in bladeShines)
                if (shine != null)
                    shine.Play(shineSweepDuration);
        // Vibration des deux manettes pendant le reflet
        Vibrations.Envoyer(shineHapticAmplitude, shineSweepDuration);

        float shineTime = shineClip != null ? Mathf.Max(shineSweepDuration, shineClip.length * 0.8f) : shineSweepDuration;
        yield return new WaitForSeconds(shineTime);

        if (readyText != null)
            readyText.SetActive(false);

        if (spawner != null)
            spawner.StartSpawning();

        if (timerCoroutine != null)
            StopCoroutine(timerCoroutine);

        timerCoroutine = StartCoroutine(GameTimer());
        startSequence = null;
    }

    private IEnumerator GameTimer()
    {
        while (gameStarted && timeRemaining > 0)
        {
            yield return new WaitForSeconds(1f);
            timeRemaining -= 1f;
            UpdateTimerUI();
        }

        if (gameStarted)
        {
            Debug.Log("Timer terminé - appel de EndGame()");
            EndGame();
        }

        timerCoroutine = null;
    }

    public void EndGame()
    {
        if (!gameStarted) return;
        gameStarted = false;
        Debug.Log("Fin de partie : chrono terminé");

        if (spawner != null)
            spawner.StopSpawning();

        if (music != null)
            music.OnGameEnd();

        // Fin de partie : tous les objets lancés encore en vol retournent dans la réserve
        ReserveObjets.RendreTous(EstObjetLance);

        // Le menu de difficulté réapparaît pour pouvoir changer avant la prochaine partie
        if (difficultySelector != null)
            difficultySelector.SetMenuVisible(true);

        RespawnStartFruit();


        // Classement (planche à droite du jeu)
        Classement.Ajouter(score, difficultySelector != null ? difficultySelector.Current : Difficulty.Normal);

        // Mise à jour du High Score
        int previousHighScore = PlayerPrefs.GetInt("HighScore", 0);
        if (score > previousHighScore)
        {
            PlayerPrefs.SetInt("HighScore", score);
            PlayerPrefs.Save();
            Debug.Log("Nouveau High Score enregistré : " + score);
        }
        UpdateHighScoreUI();

    }

    public void RespawnStartFruit()
    {
        GameObject existingStart = GameObject.FindWithTag("StartButton");
        if (existingStart != null)
        {
            Destroy(existingStart);
            Debug.Log("Ancien StartFruit supprimé avant respawn.");
        }

        // Vérifie que le spawn point est valide
        if (startFruitSpawnPoint == null)
        {
            // Essaie de le retrouver dans la scène
            GameObject foundSpawn = GameObject.Find("PointApparition_FruitDemarrage");
            if (foundSpawn != null)
            {
                startFruitSpawnPoint = foundSpawn.transform;
                Debug.Log("StartFruitSpawnPoint retrouvé automatiquement.");
            }
            else
            {
                Debug.LogWarning("Aucun StartFruitSpawnPoint trouvé, utilisation position par défaut.");
            }
        }

        // Vérifie que le prefab est valide
        if (startFruitPrefab == null)
        {
            Debug.LogWarning("StartFruitPrefab manquant, tentative de chargement depuis Resources...");
            startFruitPrefab = Resources.Load<GameObject>("Fruit_Demarrage");

            if (startFruitPrefab == null)
            {
                Debug.LogError("Aucun StartFruit trouvé !");
                return;
            }
        }

        // Calcule la position finale
        Vector3 spawnPos = startFruitSpawnPoint != null
            ? startFruitSpawnPoint.position
            : new Vector3(0, 1.2f, 0);

        // Hauteur selon la taille du joueur : un peu sous les yeux (debout ou assis)
        spawnPos.y = HauteurJoueur.Cible(startFruitBelowEyes, 0.9f, 1.6f, spawnPos.y);

        Quaternion spawnRot = startFruitSpawnPoint != null
    ? startFruitSpawnPoint.rotation
    : Quaternion.identity;

        PeauxFruits.Habiller(Instantiate(startFruitPrefab, spawnPos, spawnRot));

        Debug.Log($"StartFruit respawné à {spawnPos}");
    }


    /// <summary>Durée de la partie selon la difficulté choisie (mise à jour du chrono avant la partie).</summary>
    public void SetGameDuration(float duration)
    {
        gameDuration = duration;
        if (!gameStarted)
        {
            timeRemaining = duration;
            UpdateTimerUI();
        }
    }

    public void AddScore(int amount)
    {
        score += amount;

        if (score < 0)
            score = 0;

        UpdateScoreUI();
    }


    /// <summary>
    /// Bombe coupée : tous les fruits en l'air disparaissent (règle du jeu). En Part 1, ce code cherchait
    /// le tag « Sliceable », que les fruits n'ont pas : les fruits restaient en l'air.
    /// </summary>
    public void ResetFruitsOnBomb()
    {
        // Chaque fruit éclate avec son jus (sans point) avant de retourner à la réserve
        foreach (var l in FindObjectsByType<ObjetLance>(FindObjectsSortMode.None))
            if (l.type != ObjetLance.Type.Bombe && !l.Resolu && l.TryGetComponent(out ObjetPoole _))
                EffetsJeu.Jouer(EffetsJeu.Type.Jus, l.transform.position, SwordSlicer.FruitColor(l.gameObject));
        ReserveObjets.RendreTous(EstFruitEnVol);
    }

    public int Score => score;
    public bool PartieEnCours => gameStarted;

    static readonly System.Predicate<ObjetPoole> EstObjetLance = o => o.TryGetComponent(out ObjetLance _);
    static readonly System.Predicate<ObjetPoole> EstFruitEnVol = o => o.TryGetComponent(out ObjetLance l) && l.type != ObjetLance.Type.Bombe && !l.Resolu;

    private void UpdateScoreUI()
    {
        if (scoreText != null)
            scoreText.text = "Score : " + score;
    }

    private void UpdateTimerUI()
    {
        if (timerText != null)
            timerText.text = "Temps : " + Mathf.Ceil(timeRemaining);
    }

    private void UpdateHighScoreUI()
    {
        if (highScoreText != null)
        {
            int high = PlayerPrefs.GetInt("HighScore", 0);
            highScoreText.text = "Meilleur score : " + high;
        }
    }

    private bool TagExists(string tag)
    {
        try
        {
            // Unity lève une exception si le tag n'existe pas
            GameObject temp = new GameObject();
            bool hasTag = temp.CompareTag(tag);
            Destroy(temp);
            return true;
        }
        catch
        {
            return false;
        }
    }

}
