using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// A title panel with a Start button, built by this script so you do not have to make any UI by hand.
// Put it on an empty object called TitleScreen. The story waits until Start is pressed.
// Start works with the mouse, Space, Enter, or the A button or trigger on the controller.
// The forest and the idle animals stay visible behind it, so the title is "live".
public class TitleScreen : MonoBehaviour
{
    public StoryDirector director;
    public string title = "STEPPING IN";
    public string subtitle = "The Whispering Grove";
    public string hint = "Press Space, Enter, or A to begin";

    [Header("Placement")]
    public float distance = 2.6f;
    public float drop = 0.15f;
    public float appearAfter = 0.5f;   // seconds, so the headset has time to start tracking

    GameObject root;
    Canvas canvas;
    InputAction startAction;
    bool placed;
    bool started;
    float timer;

    void Start()
    {
        if (director == null) director = FindFirstObjectByType<StoryDirector>();
        Build();
        root.SetActive(false);

        startAction = new InputAction("Start", InputActionType.Button);
        startAction.AddBinding("<Keyboard>/space");
        startAction.AddBinding("<Keyboard>/enter");
        startAction.AddBinding("<XRController>{RightHand}/{PrimaryButton}");
        startAction.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");
        startAction.AddBinding("<XRController>{RightHand}/{TriggerButton}");
        startAction.performed += OnStartPressed;
        startAction.Enable();
    }

    void OnDestroy()
    {
        if (startAction != null)
        {
            startAction.performed -= OnStartPressed;
            startAction.Disable();
        }
    }

    void OnStartPressed(InputAction.CallbackContext ctx)
    {
        if (placed) StartGame();
    }

    void LateUpdate()
    {
        if (started) return;
        var cam = Camera.main;
        if (cam == null) return;
        timer += Time.deltaTime;

        if (!placed && timer >= appearAfter)
        {
            Vector3 fwd = cam.transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            root.transform.position = cam.transform.position + fwd * distance + Vector3.down * drop;
            canvas.worldCamera = cam;
            root.SetActive(true);
            placed = true;
        }
        if (placed)
        {
            Vector3 dir = root.transform.position - cam.transform.position;
            if (dir.sqrMagnitude > 0.001f) root.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        }
    }

    public void StartGame()
    {
        if (started) return;
        started = true;
        if (root != null) Destroy(root);
        if (director != null) director.BeginStory();
        else Debug.LogWarning("TitleScreen: no StoryDirector found, so the story could not start.");
    }

    // ---------- building the panel ----------

    void Build()
    {
        root = new GameObject("TitleCanvas", typeof(RectTransform));
        canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        root.AddComponent<GraphicRaycaster>();
        var rt = (RectTransform)root.transform;
        rt.sizeDelta = new Vector2(1000f, 640f);
        rt.localScale = Vector3.one * 0.0025f;

        var panel = MakeImage("Panel", rt, new Color(0.04f, 0.09f, 0.05f, 0.8f));
        panel.rectTransform.anchorMin = Vector2.zero;
        panel.rectTransform.anchorMax = Vector2.one;
        panel.rectTransform.offsetMin = Vector2.zero;
        panel.rectTransform.offsetMax = Vector2.zero;

        MakeText("Title", rt, title, 120, new Vector2(0f, 150f), FontStyles.Bold, new Color(1f, 0.93f, 0.7f));
        MakeText("Subtitle", rt, subtitle, 56, new Vector2(0f, 40f), FontStyles.Italic, new Color(0.85f, 0.95f, 0.8f));

        var buttonImage = MakeImage("StartButton", rt, new Color(0.25f, 0.5f, 0.25f, 1f));
        var brt = buttonImage.rectTransform;
        brt.sizeDelta = new Vector2(360f, 110f);
        brt.anchoredPosition = new Vector2(0f, -130f);
        var button = buttonImage.gameObject.AddComponent<Button>();
        button.targetGraphic = buttonImage;
        var colors = button.colors;
        colors.highlightedColor = new Color(0.55f, 0.95f, 0.55f);
        colors.pressedColor = new Color(0.7f, 1f, 0.7f);
        button.colors = colors;
        button.onClick.AddListener(StartGame);
        MakeText("StartLabel", brt, "Start", 64, Vector2.zero, FontStyles.Bold, Color.white);

        MakeText("Hint", rt, hint, 34, new Vector2(0f, -250f), FontStyles.Normal, new Color(0.8f, 0.8f, 0.8f));

        root.AddComponent<AlwaysOnTop>();
    }

    static Image MakeImage(string name, RectTransform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
        return img;
    }

    static void MakeText(string name, RectTransform parent, string text, float size, Vector2 pos, FontStyles style, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        var r = t.rectTransform;
        r.sizeDelta = new Vector2(900f, size * 1.4f);
        r.anchoredPosition = pos;
    }
}
