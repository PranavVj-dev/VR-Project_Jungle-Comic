using System.Collections;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.UI;

// Hold a button, say your line out loud, let go. The words are turned into text by Wit.ai,
// compared with the choices on screen, and if one is close enough (80 percent by default) it is picked.
// The choices can still be picked with the right thumbstick and A, so nobody has to speak.
// A small text window under the dialogue bubble shows what is happening and what was heard.
//
// Hold: the right GRIP button on the controller, or the V key at the desk.
// Needs internet and a free Wit.ai account (see the steps). Put this on an empty object called VoiceChoice.
public class VoiceChoice : MonoBehaviour
{
    [Header("Wit.ai")]
    public TextAsset tokenFile;            // a text file that contains only your Wit.ai Server Access Token
    public string apiVersion = "20230215";

    [Header("Matching")]
    [Range(0.5f, 1f)] public float matchThreshold = 0.8f;   // how close the spoken words must be to a choice
    public float minGap = 0.05f;                            // the best choice must beat the runner-up by this much

    [Header("Recording")]
    public string micNameContains = "";    // for example Oculus, to prefer the headset microphone. Empty uses the default one
    public int maxSeconds = 8;
    public float minSeconds = 0.4f;

    [Header("Scene")]
    public ChoiceNavigator navigator;
    public Canvas hudParent;               // the Dialogue System canvas, so the text window sits under the bubble

    InputAction talk;
    AudioClip clip;
    string device;
    bool recording, busy;
    float recordStart, hideAt;
    GameObject hud;
    TextMeshProUGUI statusText, heardText;

    void Awake()
    {
        talk = new InputAction("Talk", InputActionType.Button);
        talk.AddBinding("<Keyboard>/v");
        talk.AddBinding("<XRController>{RightHand}/{GripButton}");
        talk.started += OnTalkStarted;
        talk.canceled += OnTalkCanceled;
    }

    void OnEnable() { talk.Enable(); }
    void OnDisable() { talk.Disable(); }

    void Start()
    {
        if (navigator == null) navigator = FindFirstObjectByType<ChoiceNavigator>();
        if (hudParent == null)
        {
            var anchor = FindFirstObjectByType<BubbleAnchor>();
            if (anchor != null) hudParent = anchor.GetComponent<Canvas>();
        }
        BuildHud();
        Debug.Log("VoiceChoice: microphones found: " + (Microphone.devices.Length == 0 ? "none" : string.Join(", ", Microphone.devices)));
    }

    void Update()
    {
        if (recording && Time.time - recordStart >= maxSeconds - 0.1f) StartCoroutine(FinishAndSend());
        if (hud == null || busy || recording) return;
        if (Time.time < hideAt) return;   // a result is still on screen, leave it for a moment

        bool choicesShowing = navigator != null && navigator.OptionCount > 0;
        if (choicesShowing)
            Show("Hold the grip (or V) and say your line, or use the stick and A", "", new Color(0.85f, 0.95f, 0.8f));
        else if (hud.activeSelf)
            hud.SetActive(false);
    }

    // ---------- button ----------

    void OnTalkStarted(InputAction.CallbackContext ctx)
    {
        if (busy || recording) return;
        if (navigator == null || navigator.OptionCount == 0) return;   // nothing to choose right now

        if (Microphone.devices.Length == 0)
        {
            Show("No microphone found", "Check your headset or Windows sound settings", new Color(1f, 0.6f, 0.3f));
            hideAt = Time.time + 3f;
            return;
        }
        device = PickDevice();
        clip = Microphone.Start(device, false, maxSeconds, 16000);
        recording = true;
        recordStart = Time.time;
        Show("Listening... let go when you are done", "", new Color(1f, 0.9f, 0.4f));
    }

    void OnTalkCanceled(InputAction.CallbackContext ctx)
    {
        if (recording) StartCoroutine(FinishAndSend());
    }

    string PickDevice()
    {
        if (!string.IsNullOrEmpty(micNameContains))
        {
            string want = micNameContains.ToLowerInvariant();
            foreach (var d in Microphone.devices)
                if (d.ToLowerInvariant().Contains(want)) return d;
        }
        return null;   // the default microphone
    }

    // ---------- recording, sending, matching ----------

    IEnumerator FinishAndSend()
    {
        if (!recording) yield break;
        recording = false;
        busy = true;

        int pos = Microphone.GetPosition(device);
        Microphone.End(device);

        if (clip == null || pos < clip.frequency * minSeconds)
        {
            Show("Too short. Hold the button while you speak", "", new Color(1f, 0.6f, 0.3f));
            Finish(2.5f);
            yield break;
        }

        float[] data = new float[pos * clip.channels];
        clip.GetData(data, 0);
        byte[] wav = ToWav(data, clip.channels, clip.frequency);

        string token = tokenFile != null ? tokenFile.text.Trim() : "";
        if (token.Length == 0)
        {
            Show("No Wit.ai token yet", "Assign the token file on the VoiceChoice object", new Color(1f, 0.4f, 0.4f));
            Finish(4f);
            yield break;
        }

        Show("Thinking...", "", Color.white);

        string heard = "";
        using (var req = new UnityWebRequest("https://api.wit.ai/speech?v=" + apiVersion, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(wav);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Authorization", "Bearer " + token);
            req.SetRequestHeader("Content-Type", "audio/wav");
            req.timeout = 20;
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                Show("Could not reach Wit.ai", req.error + ". Use the stick and A instead", new Color(1f, 0.4f, 0.4f));
                Debug.LogWarning("VoiceChoice: " + req.responseCode + " " + req.error + " " + req.downloadHandler.text);
                Finish(4f);
                yield break;
            }
            heard = ParseTranscript(req.downloadHandler.text);
            if (heard.Length == 0)
            {
                string raw = req.downloadHandler.text;
                Debug.Log("VoiceChoice: Wit.ai replied but no words were found. Reply was: " + (raw.Length > 400 ? raw.Substring(0, 400) : raw));
            }
        }

        if (heard.Length == 0)
        {
            Show("I did not catch that", "Try again, or use the stick and A", new Color(1f, 0.6f, 0.3f));
            Finish(3f);
            yield break;
        }

        // compare with each choice
        int best = -1;
        float bestScore = 0f, second = 0f;
        for (int i = 0; i < navigator.OptionCount; i++)
        {
            float s = Score(heard, navigator.OptionText(i));
            if (s > bestScore) { second = bestScore; bestScore = s; best = i; }
            else if (s > second) second = s;
        }

        string said = "You said: \"" + heard + "\"";
        if (best >= 0 && bestScore >= matchThreshold && bestScore - second >= minGap)
        {
            string line = Plain(navigator.OptionText(best));
            Show("Matched: " + line, said + "  (" + Mathf.RoundToInt(bestScore * 100f) + "% match)", new Color(0.6f, 1f, 0.6f));
            navigator.ChooseIndex(best);
            Finish(2.5f);
        }
        else
        {
            Show("Not sure which line that was", said + ". Try again, or use the stick and A", new Color(1f, 0.7f, 0.3f));
            Finish(4f);
        }
    }

    void Finish(float hideAfter)
    {
        busy = false;
        hideAt = Time.time + hideAfter;
    }

    // Wit sends the answer in pieces, so the last "text" in the reply is the final sentence.
    static string ParseTranscript(string body)
    {
        string last = "";
        foreach (Match m in Regex.Matches(body, @"""text""\s*:\s*""((?:[^""\\]|\\.)*)"""))
            last = Regex.Unescape(m.Groups[1].Value);
        return last.Trim();
    }

    // ---------- how close are two phrases? ----------

    static float Score(string heard, string option)
    {
        string a = Normalize(heard), b = Normalize(option);
        if (a.Length == 0 || b.Length == 0) return 0f;
        return Mathf.Max(CharSimilarity(a, b), WordDice(a, b));
    }

    static string Plain(string s) { return Regex.Replace(s ?? "", "<[^>]+>", ""); }

    static string Normalize(string s)
    {
        s = Plain(s).ToLowerInvariant();
        var sb = new StringBuilder();
        foreach (char c in s)
        {
            if (char.IsLetterOrDigit(c) || c == ' ') sb.Append(c);
            else if (c == '\'' || c == '\u2019') continue;   // Buster's becomes busters
            else sb.Append(' ');
        }
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    // 1 means identical, 0 means nothing in common (letter by letter)
    static float CharSimilarity(string a, string b)
    {
        int n = a.Length, m = b.Length;
        var d = new int[n + 1, m + 1];
        for (int i = 0; i <= n; i++) d[i, 0] = i;
        for (int j = 0; j <= m; j++) d[0, j] = j;
        for (int i = 1; i <= n; i++)
            for (int j = 1; j <= m; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Mathf.Min(Mathf.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
            }
        return 1f - d[n, m] / (float)Mathf.Max(n, m);
    }

    // shared words, so a few extra or missing small words do not ruin a match
    static float WordDice(string a, string b)
    {
        var wa = new System.Collections.Generic.HashSet<string>(a.Split(' '));
        var wb = new System.Collections.Generic.HashSet<string>(b.Split(' '));
        int shared = 0;
        foreach (var w in wa) if (wb.Contains(w)) shared++;
        return 2f * shared / (wa.Count + wb.Count);
    }

    // ---------- turning the recording into a WAV file ----------

    static byte[] ToWav(float[] samples, int channels, int sampleRate)
    {
        int frames = samples.Length / channels;
        var bytes = new byte[44 + frames * 2];
        WriteText(bytes, 0, "RIFF");
        WriteInt(bytes, 4, 36 + frames * 2);
        WriteText(bytes, 8, "WAVE");
        WriteText(bytes, 12, "fmt ");
        WriteInt(bytes, 16, 16);
        WriteShort(bytes, 20, 1);            // plain PCM
        WriteShort(bytes, 22, 1);            // mono
        WriteInt(bytes, 24, sampleRate);
        WriteInt(bytes, 28, sampleRate * 2);
        WriteShort(bytes, 32, 2);
        WriteShort(bytes, 34, 16);
        WriteText(bytes, 36, "data");
        WriteInt(bytes, 40, frames * 2);
        for (int i = 0; i < frames; i++)
        {
            float v = 0f;
            for (int c = 0; c < channels; c++) v += samples[i * channels + c];
            v /= channels;
            short s = (short)(Mathf.Clamp(v, -1f, 1f) * 32767f);
            bytes[44 + i * 2] = (byte)(s & 0xff);
            bytes[45 + i * 2] = (byte)((s >> 8) & 0xff);
        }
        return bytes;
    }

    static void WriteText(byte[] b, int at, string s) { for (int i = 0; i < s.Length; i++) b[at + i] = (byte)s[i]; }
    static void WriteInt(byte[] b, int at, int v) { System.BitConverter.GetBytes(v).CopyTo(b, at); }
    static void WriteShort(byte[] b, int at, short v) { System.BitConverter.GetBytes(v).CopyTo(b, at); }

    // ---------- the text window ----------

    void Show(string status, string heard, Color color)
    {
        if (hud == null) return;
        hud.SetActive(true);
        statusText.text = status;
        statusText.color = color;
        heardText.text = heard;
    }

    void BuildHud()
    {
        if (hudParent == null)
        {
            Debug.LogWarning("VoiceChoice: no dialogue canvas found, so there is no text window. Assign Hud Parent.");
            return;
        }
        hud = new GameObject("VoiceHud", typeof(RectTransform));
        hud.transform.SetParent(hudParent.transform, false);
        var rt = (RectTransform)hud.transform;
        rt.anchorMin = new Vector2(0.5f, 0f);      // under the bottom edge of the bubble
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(1000f, 170f);
        rt.anchoredPosition = new Vector2(0f, -20f);

        var bg = hud.AddComponent<Image>();
        bg.color = new Color(0.04f, 0.09f, 0.05f, 0.85f);
        bg.raycastTarget = false;

        statusText = MakeText("Status", 38f, new Vector2(0f, 38f), FontStyles.Bold);
        heardText = MakeText("Heard", 32f, new Vector2(0f, -32f), FontStyles.Italic);
        hud.SetActive(false);
    }

    TextMeshProUGUI MakeText(string name, float size, Vector2 pos, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(hud.transform, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
        var r = t.rectTransform;
        r.sizeDelta = new Vector2(960f, size * 2.2f);
        r.anchoredPosition = pos;
        return t;
    }
}
