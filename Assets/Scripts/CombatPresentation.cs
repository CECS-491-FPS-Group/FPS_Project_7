using System.Collections.Generic;
using FishNet.Object;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Local presentation only. Network results are delivered by HitscanShooter.
public sealed class CombatPresentation : MonoBehaviour
{
    public Camera playerCamera;
    public Canvas playerCanvas;
    public GameObject bloodImpact;
    public GameObject solidImpact;
    [Min(0f)] public float recoilKick = 1.5f;
    [Min(0f)] public float recoilReturnSpeed = 8f;
    [Min(0.01f)] public float hitFlashDuration = 0.15f;
    [Min(0.1f)] public float impactLifetime = 4f;
    [Min(1)] public int maxImpacts = 16;

    private NetworkObject _player;
    private Health _health;
    private Transform _recoilPivot;
    private RectTransform _hud;
    private TMP_Text _hpText;
    private TMP_Text _ammoText;
    private GameObject _scoreboardPanel;
    private RectTransform _scoreboardDivider;
    private TMP_Text _scoreboardText;
    private TMP_Text _scoreboardStats;
    private const float ScorePadding = 24f;
    private float _scoreboardFontSize;
    private float _lastHudWidth;
    private HitscanShooter _weapon;
    private PlayerAudio _audio;
    private GameObject _hitFlash;
    private float _recoil;
    private float _flashUntil;
    private readonly Queue<GameObject> _effects = new();

    private bool LocalOwner => _player != null && _player.IsClientInitialized && _player.IsOwner;

    private void Awake()
    {
        _player = GetComponent<NetworkObject>();
        _health = GetComponent<Health>();
        _weapon = GetComponentInChildren<HitscanShooter>(true);
        _audio = gameObject.AddComponent<PlayerAudio>();
        if (GetComponent<LocalReplayCapture>() == null) gameObject.AddComponent<LocalReplayCapture>();
        if (playerCamera != null)
        {
            Transform cameraTransform = playerCamera.transform;
            _recoilPivot = new GameObject("RecoilPivot").transform;
            _recoilPivot.SetParent(cameraTransform.parent, false);
            _recoilPivot.localPosition = cameraTransform.localPosition;
            _recoilPivot.localRotation = cameraTransform.localRotation;
            cameraTransform.SetParent(_recoilPivot, false);
            cameraTransform.localPosition = Vector3.zero;
            cameraTransform.localRotation = Quaternion.identity;
        }
    }

    private void Update()
    {
        if (!LocalOwner)
        {
            if (_hud != null) _hud.gameObject.SetActive(false);
            _recoil = 0f;
            _flashUntil = 0f;
            if (_recoilPivot != null) _recoilPivot.localRotation = Quaternion.identity;
            return;
        }
        if (_hud == null) BuildHud();
        if (_hud == null) return;
        _hud.gameObject.SetActive(true);
        bool postgame = RoundTimer.Instance?.currentState == RoundTimer.gameStates.POSTGAME;
        // Dead owners have movement input disabled, including the scoreboard binding.
        bool showScores = (postgame && _health.IsDead) || GetComponent<LocalPlayerControls>()?.Held("Scoreboard") == true;
        _scoreboardPanel.SetActive(showScores);
        if (showScores) UpdateScoreboard();
        _ammoText.text = _weapon == null ? "" : $"{_weapon.WeaponName} [1/2/3]  Ammo: {_weapon.CurrentAmmo} / {_weapon.magazineSize}";
        if (_weapon != null && _weapon.IsReloading && _health != null && _health.CanAct)
            _ammoText.text += $"  Reloading... {_weapon.ReloadSecondsRemaining:0.0}s";
        if (MatchBoosts.Instance != null) _ammoText.text += "\n" + MatchBoosts.Instance.LocalText;
        _hpText.text = _health != null ? $"HP: {_health.CurrentHealth} / {_health.maxHp}  Armor: {_health.CurrentArmor}/{_health.maxArmor}" : "";
        if (!postgame && MatchScoreboard.Instance != null) _ammoText.text += $"  Streak: {MatchScoreboard.Instance.LocalStreak}";
        if (_health != null && !_health.CanAct)
        {
            _recoil = 0f;
            _flashUntil = 0f;
            if (_recoilPivot != null) _recoilPivot.localRotation = Quaternion.identity;
            int remaining = Mathf.CeilToInt((float)_health.RespawnSecondsRemaining);
            _hpText.text = _health.MatchEnded ? "Returning to lobby..." :
                postgame ? "Match over" :
                remaining > 0 ? $"Dead - respawning in {remaining}s" : "Dead - waiting for spawn";
        }
        _hitFlash.SetActive(Time.unscaledTime < _flashUntil);
    }

    // Called after Starter Assets mouse look, before the shooter samples its camera ray.
    public void PrepareAim(float pitchLimit)
    {
        if (!LocalOwner || _recoilPivot == null) return;
        _recoil = Mathf.MoveTowards(_recoil, 0f, recoilReturnSpeed * Time.unscaledDeltaTime);
        float basePitch = Mathf.DeltaAngle(0f, _recoilPivot.parent.localEulerAngles.x);
        float displayedPitch = Mathf.Clamp(basePitch - _recoil, -pitchLimit, pitchLimit);
        _recoilPivot.localRotation = Quaternion.Euler(displayedPitch - basePitch, 0f, 0f);
    }

    public void AcceptedShot(bool damagedPlayer)
    {
        if (!LocalOwner || (_health != null && !_health.CanAct)) return;
        _recoil = Mathf.Min(_recoil + recoilKick, 6f);
        if (damagedPlayer) _flashUntil = Time.unscaledTime + hitFlashDuration;
    }

    public void PlayShotAudio(bool shotgun) { if (_audio != null) _audio.Shot(shotgun); }

    public void ShowImpact(bool blood, Vector3 point, Vector3 normal)
    {
        GameObject prefab = blood ? bloodImpact : solidImpact;
        if (prefab == null) return;
        while (_effects.Count > 0 && _effects.Peek() == null) _effects.Dequeue();
        while (_effects.Count >= Mathf.Max(1, maxImpacts)) Destroy(_effects.Dequeue());
        GameObject effect = Instantiate(prefab, point + normal * 0.015f,
            Quaternion.LookRotation(blood ? normal : -normal));
        _effects.Enqueue(effect);
        Destroy(effect, blood ? 2f : Mathf.Max(0.1f, impactLifetime));
    }

    private void BuildHud()
    {
        if (playerCanvas == null) return;
        _hud = new GameObject("CombatHUD", typeof(RectTransform)).GetComponent<RectTransform>();
        _hud.SetParent(playerCanvas.transform, false);
        _hud.anchorMin = Vector2.zero;
        _hud.anchorMax = Vector2.one;
        _hud.offsetMin = _hud.offsetMax = Vector2.zero;
        AddLine("CrosshairHorizontal", new Vector2(12f, 2f), 0f, Color.white, _hud);
        AddLine("CrosshairVertical", new Vector2(2f, 12f), 0f, Color.white, _hud);
        RectTransform flash = new GameObject("ConfirmedHit", typeof(RectTransform)).GetComponent<RectTransform>();
        flash.SetParent(_hud, false);
        flash.anchorMin = flash.anchorMax = new Vector2(0.5f, 0.5f);
        flash.anchoredPosition = Vector2.zero;
        AddLine("DiagonalA", new Vector2(22f, 2f), 45f, Color.yellow, flash);
        AddLine("DiagonalB", new Vector2(22f, 2f), -45f, Color.yellow, flash);
        _hitFlash = flash.gameObject;
        _hitFlash.SetActive(false);
        TMP_Text template = playerCanvas.GetComponentInChildren<TMP_Text>(true);
        _hpText = new GameObject("HealthText", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        _hpText.transform.SetParent(_hud, false);
        if (template != null) _hpText.font = template.font;
        _hpText.fontSize = 28f;
        _hpText.color = Color.white;
        _hpText.raycastTarget = false;
        _hpText.alignment = TextAlignmentOptions.BottomLeft;
        RectTransform rect = _hpText.rectTransform;
        rect.anchorMin = rect.anchorMax = Vector2.zero;
        rect.pivot = Vector2.zero;
        rect.anchoredPosition = new Vector2(24f, 24f);
        rect.sizeDelta = new Vector2(420f, 45f);
        _ammoText = Instantiate(_hpText, _hud);
        _ammoText.name = "AmmoText";
        _ammoText.rectTransform.anchoredPosition = new Vector2(24f, 74f);
        _ammoText.rectTransform.sizeDelta = new Vector2(900f, 90f);
        // Visual-only subtree from Divyanshu's Canvas; no demo score/XP scripts.
        _scoreboardPanel = Instantiate(Resources.Load<GameObject>("MultiplayerScoreboard"), _hud);
        RectTransform panelRect = (RectTransform)_scoreboardPanel.transform;
        panelRect.sizeDelta = new Vector2(640f, 340f);
        _scoreboardDivider = (RectTransform)panelRect.Find("ScoreboardDivider");
        _scoreboardText = _scoreboardPanel.transform.Find("ScoreboardTextPlayer").GetComponent<TMP_Text>();
        _scoreboardStats = _scoreboardPanel.transform.Find("ScoreboardTestSoldier").GetComponent<TMP_Text>();
        _scoreboardFontSize = _scoreboardText.fontSize;
        ConfigureScoreColumn(_scoreboardText, 0f, 0.5f);
        ConfigureScoreColumn(_scoreboardStats, 0.5f, 1f);
        _scoreboardPanel.SetActive(false);
    }

    private void UpdateScoreboard()
    {
        MatchScoreboard scores = MatchScoreboard.Instance;
        string names = scores != null ? scores.PlayerNamesText : "PLAYERS\n\nWaiting...";
        string stats = scores != null ? scores.PlayerStatsText : "KILLS / DEATHS";
        float hudWidth = _hud.rect.width;
        if (_scoreboardText.text == names && _scoreboardStats.text == stats && _lastHudWidth == hudWidth) return;
        _lastHudWidth = hudWidth;
        _scoreboardText.text = names;
        _scoreboardStats.text = stats;

        // Keep the divider centered when both columns fit. Give a long name the
        // spare space beside the stats before scaling both columns together.
        _scoreboardText.fontSize = _scoreboardStats.fontSize = _scoreboardFontSize;
        float namesWidth = _scoreboardText.preferredWidth + 1f;
        float statsWidth = _scoreboardStats.preferredWidth + 1f;
        float content = namesWidth + statsWidth;
        float width = Mathf.Min(Mathf.Max(640f, content + 4f * ScorePadding), Mathf.Max(320f, hudWidth - 32f));
        ((RectTransform)_scoreboardPanel.transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        float scale = Mathf.Min(1f, (width - 4f * ScorePadding) / content);
        float split = Mathf.Clamp(0.5f, (namesWidth * scale + 2f * ScorePadding) / width,
            1f - (statsWidth * scale + 2f * ScorePadding) / width);
        _scoreboardText.rectTransform.anchorMax = new Vector2(split, 1f);
        _scoreboardStats.rectTransform.anchorMin = new Vector2(split, 0f);
        _scoreboardDivider.anchorMin = _scoreboardDivider.anchorMax = new Vector2(split, 0.5f);
        _scoreboardText.fontSize = _scoreboardStats.fontSize = _scoreboardFontSize * scale;
    }

    private static void ConfigureScoreColumn(TMP_Text text, float left, float right)
    {
        text.richText = false;
        text.parseCtrlCharacters = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.rectTransform.anchorMin = new Vector2(left, 0f);
        text.rectTransform.anchorMax = new Vector2(right, 1f);
        text.rectTransform.offsetMin = Vector2.one * ScorePadding;
        text.rectTransform.offsetMax = -Vector2.one * ScorePadding;
    }
    private static void AddLine(string name, Vector2 size, float angle, Color color, Transform parent)
    {
        Image line = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        line.transform.SetParent(parent, false);
        line.color = color;
        line.raycastTarget = false;
        line.rectTransform.anchorMin = line.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        line.rectTransform.anchoredPosition = Vector2.zero;
        line.rectTransform.sizeDelta = size;
        line.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
    }

    private void OnDestroy()
    {
        if (_hud != null) Destroy(_hud.gameObject);
        foreach (GameObject effect in _effects) if (effect != null) Destroy(effect);
    }
}
