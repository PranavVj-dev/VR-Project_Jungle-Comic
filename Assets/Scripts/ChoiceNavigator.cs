using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Choose dialogue options with the RIGHT thumbstick (up and down) and confirm with A or the trigger.
// When no choices are showing, A or the trigger moves the dialogue on to the next line.
// At the desk: Up and Down arrows to choose, Enter to confirm.
// Put this on an empty object called ChoiceNavigator and drag the Options Presenter into Options Root.
public class ChoiceNavigator : MonoBehaviour
{
    public Transform optionsRoot;            // the Options Presenter under the Dialogue System canvas
    public float stickThreshold = 0.6f;
    public float selectedScale = 1.08f;      // the highlighted choice is drawn a little larger
    public bool advanceWithButtons = true;   // untick if A makes the dialogue skip two lines at once

    InputAction stick, keys, press, enter;
    readonly List<Selectable> options = new List<Selectable>();
    int index;
    bool stickHeld;
    float scanTimer;
    Component lineAdvancer;
    bool warnedAdvance;

    void Awake()
    {
        stick = new InputAction("Choose", InputActionType.Value);
        stick.AddBinding("<XRController>{RightHand}/{Primary2DAxis}");

        keys = new InputAction("ChooseKeys", InputActionType.Value);
        keys.AddCompositeBinding("1DAxis")
            .With("Negative", "<Keyboard>/downArrow")
            .With("Positive", "<Keyboard>/upArrow");

        press = new InputAction("Press", InputActionType.Button);
        press.AddBinding("<XRController>{RightHand}/{PrimaryButton}");
        press.AddBinding("<XRController>{RightHand}/{TriggerButton}");

        enter = new InputAction("Enter", InputActionType.Button);
        enter.AddBinding("<Keyboard>/enter");
        enter.AddBinding("<Keyboard>/numpadEnter");
    }

    void OnEnable()
    {
        stick.Enable(); keys.Enable(); press.Enable(); enter.Enable();
        press.performed += OnPress;
        enter.performed += OnEnter;
    }

    void OnDisable()
    {
        press.performed -= OnPress;
        enter.performed -= OnEnter;
        stick.Disable(); keys.Disable(); press.Disable(); enter.Disable();
    }

    // used by VoiceChoice
    public int OptionCount { get { return options.Count; } }

    public string OptionText(int i)
    {
        if (i < 0 || i >= options.Count) return "";
        var t = options[i].GetComponentInChildren<TMP_Text>(true);
        return t != null ? t.text : options[i].gameObject.name;
    }

    public void ChooseIndex(int i)
    {
        if (i < 0 || i >= options.Count) return;
        index = i;
        Highlight();
        Choose();
    }

    void Start()
    {
        if (optionsRoot == null)
        {
            var go = GameObject.Find("Options Presenter");
            if (go != null) optionsRoot = go.transform;
        }
    }

    void Update()
    {
        scanTimer -= Time.unscaledDeltaTime;
        if (scanTimer <= 0f)
        {
            scanTimer = 0.1f;
            Scan();
        }
        if (options.Count == 0) { stickHeld = false; return; }

        float y = stick.ReadValue<Vector2>().y + keys.ReadValue<float>();
        if (!stickHeld && y > stickThreshold) { index = (index - 1 + options.Count) % options.Count; stickHeld = true; Highlight(); }
        else if (!stickHeld && y < -stickThreshold) { index = (index + 1) % options.Count; stickHeld = true; Highlight(); }
        else if (Mathf.Abs(y) < 0.3f) stickHeld = false;
    }

    void Scan()
    {
        var previous = options.Count > 0 && index < options.Count ? options[index] : null;
        options.Clear();
        if (optionsRoot != null)
        {
            foreach (var s in optionsRoot.GetComponentsInChildren<Selectable>(false))
                if (s != null && s.IsInteractable() && s.gameObject.activeInHierarchy) options.Add(s);
        }
        if (options.Count == 0) return;
        index = previous != null && options.Contains(previous) ? options.IndexOf(previous) : 0;
        Highlight();
    }

    void Highlight()
    {
        for (int i = 0; i < options.Count; i++)
            options[i].transform.localScale = (i == index) ? Vector3.one * selectedScale : Vector3.one;
        if (EventSystem.current != null && index < options.Count)
            EventSystem.current.SetSelectedGameObject(options[index].gameObject);
    }

    void OnPress(InputAction.CallbackContext ctx)
    {
        if (options.Count > 0) Choose();
        else if (advanceWithButtons) AdvanceLine();
    }

    void OnEnter(InputAction.CallbackContext ctx)
    {
        if (options.Count > 0) Choose();
    }

    void Choose()
    {
        if (index >= options.Count || EventSystem.current == null) return;
        var target = options[index].gameObject;
        var data = new PointerEventData(EventSystem.current);
        data.button = PointerEventData.InputButton.Left;
        data.pointerPress = target;

        // different versions of the option buttons listen for different events, so try each one in turn
        if (ExecuteEvents.CanHandleEvent<ISubmitHandler>(target))
        {
            ExecuteEvents.Execute(target, data, ExecuteEvents.submitHandler);
        }
        else if (ExecuteEvents.CanHandleEvent<IPointerClickHandler>(target))
        {
            ExecuteEvents.Execute(target, data, ExecuteEvents.pointerClickHandler);
        }
        else
        {
            var button = target.GetComponentInParent<Button>();
            if (button != null) button.onClick.Invoke();
            else Debug.LogWarning("ChoiceNavigator: the highlighted choice '" + target.name + "' does not respond to submit or click.");
        }
    }

    // Asks Yarn Spinner's Line Advancer to go to the next line.
    // This is done by name, so it still compiles if your version names things a little differently.
    void AdvanceLine()
    {
        if (lineAdvancer == null)
        {
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (mb != null && mb.GetType().Name == "LineAdvancer") { lineAdvancer = mb; break; }
            }
        }
        if (lineAdvancer == null) return;

        var type = lineAdvancer.GetType();
        var method = type.GetMethod("RequestNextLine", BindingFlags.Public | BindingFlags.Instance, null, System.Type.EmptyTypes, null);
        if (method == null) method = type.GetMethod("RequestLineHurryUp", BindingFlags.Public | BindingFlags.Instance, null, System.Type.EmptyTypes, null);
        if (method == null)
        {
            if (!warnedAdvance)
            {
                warnedAdvance = true;
                Debug.LogWarning("ChoiceNavigator: could not find a way to advance the line on the Line Advancer. Set its own input to use the controller button instead.");
            }
            return;
        }
        method.Invoke(lineAdvancer, null);
    }
}
