using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class GraphicsOptions
{
    public static readonly Vector2Int[] Sizes = { new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), Vector2Int.zero };
    public static readonly string[] TextureNames = { "High", "Medium", "Low" };

    public static int Size { get; private set; }
    public static bool Fullscreen { get; private set; }
    public static int Texture { get; private set; }
    public static bool VSync { get; private set; }
    public static event System.Action Changed;

    const string Prefix = "graphics.";

    public static Vector2Int Pixels
    {
        get { return Sizes[Size] == Vector2Int.zero ? new Vector2Int(Display.main.systemWidth, Display.main.systemHeight) : Sizes[Size]; }
    }

    public static string SizeName
    {
        get { return (Sizes[Size] == Vector2Int.zero ? "Native " : "") + Pixels.x + " x " + Pixels.y; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Load()
    {
        if (PlayerPrefs.HasKey(Prefix + "size"))
        {
            Size = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "size"), 0, Sizes.Length - 1);
            Fullscreen = PlayerPrefs.GetInt(Prefix + "fullscreen", 1) == 1;
            Texture = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "texture"), 0, TextureNames.Length - 1);
            VSync = PlayerPrefs.GetInt(Prefix + "vsync") == 1;
            Apply();
            return;
        }
        Size = Sizes.Length - 1;
        for (int i = 0; i < Sizes.Length; i++)
        {
            if (Sizes[i].x == Screen.width && Sizes[i].y == Screen.height)
            {
                Size = i;
            }
        }
        Fullscreen = Screen.fullScreen;
        Texture = Mathf.Clamp(QualitySettings.globalTextureMipmapLimit, 0, TextureNames.Length - 1);
        VSync = QualitySettings.vSyncCount > 0;
    }

    public static void NextSize()
    {
        int next = Size;
        do
        {
            next = (next + 1) % Sizes.Length;
        }
        while (Sizes[next].x > Display.main.systemWidth || Sizes[next].y > Display.main.systemHeight);
        Set(next, Fullscreen, Texture, VSync);
    }

    public static void Set(int size, bool fullscreen, int texture, bool vSync)
    {
        Size = Mathf.Clamp(size, 0, Sizes.Length - 1);
        Fullscreen = fullscreen;
        Texture = Mathf.Clamp(texture, 0, TextureNames.Length - 1);
        VSync = vSync;
        Apply();
        PlayerPrefs.SetInt(Prefix + "size", Size);
        PlayerPrefs.SetInt(Prefix + "fullscreen", Fullscreen ? 1 : 0);
        PlayerPrefs.SetInt(Prefix + "texture", Texture);
        PlayerPrefs.SetInt(Prefix + "vsync", VSync ? 1 : 0);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    public static void ResetSaved()
    {
        foreach (string key in new[] { "size", "fullscreen", "texture", "vsync" })
        {
            PlayerPrefs.DeleteKey(Prefix + key);
        }
        PlayerPrefs.Save();
    }

    static void Apply()
    {
        Vector2Int pixels = Pixels;
        Screen.SetResolution(pixels.x, pixels.y, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        QualitySettings.globalTextureMipmapLimit = Texture;
        QualitySettings.vSyncCount = VSync ? 1 : 0;
        Debug.Log("[Graphics] applied resolution=" + pixels.x + "x" + pixels.y + " display=" + (Fullscreen ? "Fullscreen" : "Windowed") +
            " textureQuality=" + TextureNames[Texture] + " vSync=" + (VSync ? "On" : "Off"));
    }
}

public sealed class GraphicsSettingsUI : MonoBehaviour
{
    TMP_Text size;
    TMP_Text display;
    TMP_Text texture;
    TMP_Text vSync;
    TMP_Text status;
    int frames;
    float since;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Install(SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Install(scene);
    }

    static void Install(Scene scene)
    {
        if (scene.name != "MainMenu")
        {
            return;
        }
        Canvas canvas = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.GetComponentInChildren<GraphicsSettingsUI>(true) != null)
            {
                return;
            }
            foreach (Canvas candidate in root.GetComponentsInChildren<Canvas>(true))
            {
                if (candidate.name == "SettingsMenuCanvas")
                {
                    canvas = candidate;
                }
            }
        }
        if (canvas == null)
        {
            return;
        }
        GameObject panel = new GameObject("Graphics Settings", typeof(RectTransform), typeof(Image));
        panel.layer = canvas.gameObject.layer;
        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.SetParent(canvas.transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(172, -30);
        rect.sizeDelta = new Vector2(330, 231);
        panel.GetComponent<Image>().color = new Color(.06f, .075f, .1f, .96f);
        GraphicsSettingsUI ui = panel.AddComponent<GraphicsSettingsUI>();
        Label(rect, "Graphics", new Vector2(0, 92), 20, 300);
        ui.size = Row(rect, "Resolution", 56, GraphicsOptions.NextSize);
        ui.display = Row(rect, "Display", 21, () => GraphicsOptions.Set(GraphicsOptions.Size, !GraphicsOptions.Fullscreen, GraphicsOptions.Texture, GraphicsOptions.VSync));
        ui.texture = Row(rect, "Texture Quality", -14, () => GraphicsOptions.Set(GraphicsOptions.Size, GraphicsOptions.Fullscreen,
            (GraphicsOptions.Texture + 1) % GraphicsOptions.TextureNames.Length, GraphicsOptions.VSync));
        ui.vSync = Row(rect, "V-Sync", -49, () => GraphicsOptions.Set(GraphicsOptions.Size, GraphicsOptions.Fullscreen, GraphicsOptions.Texture, !GraphicsOptions.VSync));
        ui.status = Label(rect, "", new Vector2(0, -92), 13, 300);
        ui.status.color = new Color(.7f, .75f, .8f);
        ui.Refresh();
    }

    static TMP_Text Row(RectTransform parent, string label, float y, UnityEngine.Events.UnityAction onClick)
    {
        Label(parent, label, new Vector2(-95, y), 16, 135);
        GameObject obj = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button));
        obj.layer = parent.gameObject.layer;
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(65, y);
        rect.sizeDelta = new Vector2(170, 28);
        obj.GetComponent<Image>().color = new Color(.16f, .22f, .3f);
        obj.GetComponent<Button>().onClick.AddListener(onClick);
        return Label(rect, "", Vector2.zero, 15, 170);
    }

    static TMP_Text Label(RectTransform parent, string text, Vector2 position, float size, float width)
    {
        GameObject obj = new GameObject(text.Length > 0 ? text : "Value", typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.layer = parent.gameObject.layer;
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(width, 30);
        TMP_Text label = obj.GetComponent<TMP_Text>();
        label.font = TMP_Settings.defaultFontAsset;
        label.text = text;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;
        return label;
    }

    void OnEnable()
    {
        GraphicsOptions.Changed += Refresh;
        Transform audio = transform.parent != null ? transform.parent.Find("Local Audio Settings") : null;
        if (audio is RectTransform audioRect)
        {
            audioRect.anchoredPosition = new Vector2(-172, audioRect.anchoredPosition.y);
        }
        since = Time.unscaledTime;
        frames = 0;
        Refresh();
    }

    void OnDisable()
    {
        GraphicsOptions.Changed -= Refresh;
    }

    void Refresh()
    {
        if (size == null)
        {
            return;
        }
        size.text = GraphicsOptions.SizeName;
        display.text = GraphicsOptions.Fullscreen ? "Fullscreen" : "Windowed";
        texture.text = GraphicsOptions.TextureNames[GraphicsOptions.Texture];
        vSync.text = GraphicsOptions.VSync ? "On" : "Off";
    }

    void Update()
    {
        frames++;
        float elapsed = Time.unscaledTime - since;
        if (elapsed < .5f || status == null)
        {
            return;
        }
        status.text = "Now: " + Screen.width + " x " + Screen.height + ", " + Mathf.RoundToInt(frames / elapsed) + " fps";
        frames = 0;
        since = Time.unscaledTime;
    }
}
