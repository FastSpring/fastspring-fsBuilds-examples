using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using Utils;

public class EggGameManager : MonoBehaviour
{
    private const int RoundCost = 10;
    private const int RequestTimeoutSeconds = 20;

    public static EggGameManager Instance { get; private set; }

    [SerializeField] private MonsterSpawner monsterSpawner;
    [SerializeField] private EggGameUI eggGameUI;
    [SerializeField] private float roundDuration = 30f;
    [SerializeField] private LevelDisplay levelDisplay;

    private int _score = 0;
    private float _timeRemaining;
    private int _lastShownSecond = -1;
    private bool _roundActive = false;
    private bool _roundStarting = false;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        StartCoroutine(SpendAndStartRound());
    }

    private IEnumerator SpendAndStartRound()
    {
        // A double tap on Play Again must not spend twice or start two rounds.
        if (_roundStarting) yield break;
        _roundStarting = true;

        var token = Managers.AuthManager.Instance?.AccessToken;
        if (string.IsNullOrEmpty(token))
        {
            Debug.LogWarning("[EggGameManager] No access token, starting without spending.");
            StartRound();
            yield break;
        }

        using var request = CreateBackendPost("/spend", $"{{\"amount\": {RoundCost}}}", token);
        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success)
        {
            Debug.Log($"[EggGameManager] Spent {RoundCost} coins: {request.downloadHandler.text}");
            Managers.EconomyManager.Instance?.Fetch();
        }
        else
        {
            Debug.LogWarning($"[EggGameManager] Spend failed: {request.error} — starting anyway");
        }

        StartRound();
    }

    private void StartRound()
    {
        _score = 0;
        _timeRemaining = roundDuration;
        _roundActive = true;
        _roundStarting = false;
        _lastShownSecond = -1;
        eggGameUI.UpdateScore(0);
        eggGameUI.UpdateTimer((int)roundDuration);
        monsterSpawner.StartSpawning();
    }

    private void Update()
    {
        if (!_roundActive) return;

        _timeRemaining -= Time.deltaTime;

        // The label only changes once a second, so only touch it then.
        var secondsLeft = Mathf.CeilToInt(_timeRemaining);
        if (secondsLeft != _lastShownSecond)
        {
            _lastShownSecond = secondsLeft;
            eggGameUI.UpdateTimer(secondsLeft);
        }

        if (_timeRemaining <= 0)
        {
            EndRound();
        }
    }

    private void EndRound()
    {
        _roundActive = false;
        monsterSpawner.StopSpawning();

        foreach (var monster in FindObjectsByType<Monster>(FindObjectsSortMode.None))
        {
            Destroy(monster.gameObject);
        }

        eggGameUI.ShowRoundComplete(_score);
        StartCoroutine(EarnCoins(_score));
        StartCoroutine(EarnEggs(_score));
        StartCoroutine(CheckLevelUp(_score));

        if (levelDisplay != null)
        {
            _ = levelDisplay.RefreshDisplay();
        }
    }

    public void AddScore(int amount)
    {
        if (!_roundActive) return;

        _score += amount;
        eggGameUI.UpdateScore(_score);
    }

    public int GetSelectedEggDamage()
    {
        return EggInventory.Instance?.GetSelectedDamage() ?? 1;
    }

    // Wired to the Play Again button in GameplayScene.
    public void PlayAgain()
    {
        eggGameUI.HideRoundComplete();
        StartCoroutine(SpendAndStartRound());
    }

    private IEnumerator EarnCoins(int amount)
    {
        if (amount <= 0) yield break;

        var token = Managers.AuthManager.Instance?.AccessToken;
        if (string.IsNullOrEmpty(token)) yield break;

        using var request = CreateBackendPost("/earn", $"{{\"amount\": {amount}}}", token);
        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success)
        {
            Debug.Log($"[EggGameManager] Earned {amount} coins: {request.downloadHandler.text}");
            Managers.EconomyManager.Instance?.Fetch();
        }
        else
        {
            Debug.LogWarning($"[EggGameManager] Earn failed: {request.error}");
        }
    }

    private IEnumerator EarnEggs(int score)
    {
        if (score <= 0) yield break;

        var token = Managers.AuthManager.Instance?.AccessToken;
        if (string.IsNullOrEmpty(token)) yield break;

        using var request = CreateBackendPost("/earnEggs", $"{{\"score\": {score}}}", token);
        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success)
        {
            Debug.Log($"[EggGameManager] Earned eggs: {request.downloadHandler.text}");
        }
        else
        {
            Debug.LogWarning($"[EggGameManager] EarnEggs failed: {request.error}");
        }
    }

    private IEnumerator CheckLevelUp(int xpEarned)
    {
        if (xpEarned <= 0) yield break;

        var token = Managers.AuthManager.Instance?.AccessToken;
        if (string.IsNullOrEmpty(token)) yield break;

        using var request = CreateBackendPost("/checkLevelUp", $"{{\"xpEarned\": {xpEarned}}}", token);
        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success)
        {
            Debug.Log($"[EggGameManager] Level check: {request.downloadHandler.text}");
        }
        else
        {
            Debug.LogWarning($"[EggGameManager] CheckLevelUp failed: {request.error}");
        }
    }

    // The backend calls above all send a small JSON body with the player's Unity token.
    private static UnityWebRequest CreateBackendPost(string path, string jsonBody, string token)
    {
        var request = new UnityWebRequest($"{StoreConfig.BackendBaseUrl}{path}", UnityWebRequest.kHttpVerbPOST)
        {
            uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody)),
            downloadHandler = new DownloadHandlerBuffer(),
            timeout = RequestTimeoutSeconds
        };
        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader("Authorization", token);
        return request;
    }
}
