using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Makes everything on a canvas draw over the 3D scene, so dialogue is never hidden
// behind trees, the boulder, the vine or other animals.
// BubbleAnchor and TitleScreen add this for you. It needs UIAlwaysOnTop.shader in the project.
// It rechecks a few times a second, because the choice buttons are created while the game runs.
public class AlwaysOnTop : MonoBehaviour
{
    Material imageMaterial;
    Shader textShader;
    readonly Dictionary<int, Material> textMaterials = new Dictionary<int, Material>();
    float nextCheck;
    bool warned;

    void Awake()
    {
        var sh = Shader.Find("Custom/UIAlwaysOnTop");
        if (sh != null) imageMaterial = new Material(sh);
        textShader = Shader.Find("TextMeshPro/Distance Field Overlay");
        if ((sh == null || textShader == null) && !warned)
        {
            warned = true;
            Debug.LogWarning("AlwaysOnTop: could not find a shader (UIAlwaysOnTop.shader or TextMeshPro Distance Field Overlay). Bubbles may be hidden behind objects.");
        }
    }

    void LateUpdate()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.1f;
        Apply();
    }

    void Apply()
    {
        foreach (var g in GetComponentsInChildren<Graphic>(true))
        {
            var text = g as TMP_Text;
            if (text != null)
            {
                FixText(text);
            }
            else if (imageMaterial != null && g.material != imageMaterial)
            {
                g.material = imageMaterial;
            }
        }
    }

    void FixText(TMP_Text t)
    {
        if (textShader == null) return;
        Material current = t.fontSharedMaterial;
        if (current == null || current.shader == textShader) return;

        int key = current.GetInstanceID();
        Material overlay;
        if (!textMaterials.TryGetValue(key, out overlay))
        {
            overlay = new Material(current);
            overlay.shader = textShader;
            textMaterials[key] = overlay;
        }
        t.fontSharedMaterial = overlay;
    }
}
