using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
// Controls the full-screen UI shown while LAN host migration is running.
// Keep this component on the persistent NetworkManager, not on overlayRoot,
// because overlayRoot is normally inactive.
public sealed class HostMigrationOverlay : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private GameObject overlayRoot;
    [SerializeField] private RawImage animationImage;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text statusText;

    [Header("Animation Frames")]
    [SerializeField] private Texture2D unpluggedFrame;
    [SerializeField] private Texture2D connectedFrame;
    [SerializeField, Min(0.1f)] private float secondsPerFrame = 1f;

    [Header("Displayed Text")]
    [SerializeField] private string title = "HOST CONNECTION LOST";
    [SerializeField] private string status = "Migrating host";
    [SerializeField] private bool animateStatusDots = true;

    [Header("Editor Test")]
    [SerializeField, Min(1f)] private float testDurationSeconds = 6f;

    private bool _isVisible;
    private bool _manualVisible;
    private int _frameIndex;
    private int _lastDotCount = -1;
    private float _nextFrameTime;
    private float _testUntilTime = -1f;

    private void Awake()
    {
        if (overlayRoot == gameObject)
        {
            Debug.LogError(
                "HostMigrationOverlay must be placed on NetworkManager, " +
                "not on the overlay object that it hides.",
                this);
        }

        ApplyTitle();
        SetVisible(false);
    }

    private void Update()
    {
        bool automaticMigration =
            LanHostMigrationManager.MigrationInProgress;
        bool editorTest = Time.unscaledTime < _testUntilTime;
        bool shouldBeVisible =
            automaticMigration || editorTest || _manualVisible;

        if (shouldBeVisible != _isVisible)
            SetVisible(shouldBeVisible);

        if (!_isVisible)
            return;

        AnimateIcon();
        AnimateStatusText();
    }

    // These public methods are available if a later migration stage needs to
    // control the overlay directly instead of using MigrationInProgress.
    public void ShowOverlay()
    {
        _manualVisible = true;
        SetVisible(true);
    }

    public void HideOverlay()
    {
        _manualVisible = false;
        _testUntilTime = -1f;

        if (!LanHostMigrationManager.MigrationInProgress)
            SetVisible(false);
    }

    public void SetStatus(string message)
    {
        status = string.IsNullOrWhiteSpace(message)
            ? "Migrating host"
            : message.Trim();
        _lastDotCount = -1;
        AnimateStatusText();
    }

#if UNITY_EDITOR
    [ContextMenu("TEST - Show Migration Overlay")]
    private void TestShowMigrationOverlay()
    {
        _testUntilTime =
            Time.unscaledTime + Mathf.Max(1f, testDurationSeconds);
        SetVisible(true);
    }

    [ContextMenu("TEST - Hide Migration Overlay")]
    private void TestHideMigrationOverlay()
    {
        _testUntilTime = -1f;
        _manualVisible = false;
        SetVisible(false);
    }
#endif

    private void SetVisible(bool visible)
    {
        _isVisible = visible;

        if (overlayRoot != null && overlayRoot != gameObject)
            overlayRoot.SetActive(visible);

        if (!visible)
            return;

        ApplyTitle();
        _frameIndex = 0;
        _nextFrameTime = Time.unscaledTime + secondsPerFrame;
        _lastDotCount = -1;
        ApplyCurrentFrame();
        AnimateStatusText();
    }

    private void AnimateIcon()
    {
        if (animationImage == null ||
            Time.unscaledTime < _nextFrameTime)
        {
            return;
        }

        _frameIndex = (_frameIndex + 1) % 2;
        _nextFrameTime =
            Time.unscaledTime + Mathf.Max(0.1f, secondsPerFrame);
        ApplyCurrentFrame();
    }

    private void ApplyCurrentFrame()
    {
        if (animationImage == null)
            return;

        Texture2D selectedFrame =
            _frameIndex == 0 ? unpluggedFrame : connectedFrame;

        if (selectedFrame != null)
            animationImage.texture = selectedFrame;
    }

    private void ApplyTitle()
    {
        if (titleText != null)
            titleText.text = title;
    }

    private void AnimateStatusText()
    {
        if (statusText == null)
            return;

        int dotCount = animateStatusDots
            ? Mathf.FloorToInt(Time.unscaledTime * 2f) % 3 + 1
            : 0;

        if (dotCount == _lastDotCount)
            return;

        _lastDotCount = dotCount;
        statusText.text = status + new string('.', dotCount);
    }
}
