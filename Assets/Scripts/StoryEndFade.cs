using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Attach to an empty GameObject and link BeginEndSequence() to DialogueRunner's On Dialogue Complete event.
public class StoryEndFade : MonoBehaviour
{
    [Header("Timing")]
    public float delayBeforeFade = 1.5f;
    public float fadeToBlackSeconds = 2.0f;
    public float creditsHoldSeconds = 5.0f;

    [Header("Text")]
    public string titleText = "Thank You for Playing";
    [TextArea(3, 8)]
    public string creditsText = "The Whispering Grove\n\nCreated by Pranav\nPowered by Unity, Yarn Spinner & Wit.ai";

    bool triggered;

    public void BeginEndSequence()
    {
        if (triggered) return;
        triggered = true;
        StartCoroutine(RunEndSequence());
    }

    IEnumerator RunEndSequence()
    {
        yield return new WaitForSeconds(delayBeforeFade);

        Camera cam = Camera.main;
        if (cam == null)
        {
            ExitPlayMode();
            yield break;
        }

        // Build a World Space black panel attached to the VR camera so it covers the player's view
        var canvasGo = new GameObject("EndFadeCanvas", typeof(Canvas), typeof(CanvasGroup));
        canvasGo.transform.SetParent(cam.transform, false);
        canvasGo.transform.localPosition = new Vector3(0f, 0f, 0.6f);
        canvasGo.transform.localRotation = Quaternion.identity;
        canvasGo.transform.localScale = Vector3.one * 0.002f;

        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 999;

        var rt = (RectTransform)canvasGo.transform;
        rt.sizeDelta = new Vector2(1600f, 1600f);

        var bgGroup = canvasGo.GetComponent<CanvasGroup>();
        bgGroup.alpha = 0f;

        var bg = canvasGo.AddComponent<Image>();
        bg.color = Color.black;

        // Fade to black
        float t = 0f;
        while (t < fadeToBlackSeconds)
        {
            t += Time.unscaledDeltaTime;
            bgGroup.alpha = Mathf.Clamp01(t / fadeToBlackSeconds);
            yield return null;
        }
        bgGroup.alpha = 1f;

        // Build and fade in the thank-you & credits text
        var textRoot = new GameObject("CreditsRoot", typeof(RectTransform), typeof(CanvasGroup));
        textRoot.transform.SetParent(canvasGo.transform, false);
        var textGroup = textRoot.GetComponent<CanvasGroup>();
        textGroup.alpha = 0f;

        MakeText(textRoot.transform, titleText, 48f, new Vector2(0f, 80f), FontStyles.Bold);
        MakeText(textRoot.transform, creditsText, 26f, new Vector2(0f, -40f), FontStyles.Normal);

        t = 0f;
        while (t < 1.0f)
        {
            t += Time.unscaledDeltaTime;
            textGroup.alpha = Mathf.Clamp01(t / 1.0f);
            yield return null;
        }
        textGroup.alpha = 1f;

        yield return new WaitForSecondsRealtime(creditsHoldSeconds);
        ExitPlayMode();
    }

    TextMeshProUGUI MakeText(Transform parent, string content, float size, Vector2 pos, FontStyles style)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = content;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        var r = tmp.rectTransform;
        r.sizeDelta = new Vector2(900f, 300f);
        r.anchoredPosition = pos;
        return tmp;
    }

    void ExitPlayMode()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}