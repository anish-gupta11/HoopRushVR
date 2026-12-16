using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Extra controller buttons (A = jump is handled by the XR rig's Jump Provider):
///   B = call the nearest free ball to the right hand,  Y = to the left hand (it floats there: grab it with the trigger),
///   X = restart the current game mode,  right thumbstick click = show/hide the aiming guide.
/// Keyboard equivalents in the Editor: B, Y, X and G.
/// </summary>
public class ControllerShortcuts : MonoBehaviour
{
    [SerializeField] NearFarInteractor rightHand;
    [SerializeField] NearFarInteractor leftHand;
    [SerializeField] AudioSource recallSound;

    InputAction recallRight, recallLeft, restart, toggleGuide;

    void OnEnable()
    {
        recallRight = Make("<XRController>{RightHand}/secondaryButton", "<Keyboard>/b");
        recallLeft = Make("<XRController>{LeftHand}/secondaryButton", "<Keyboard>/y");
        restart = Make("<XRController>{LeftHand}/primaryButton", "<Keyboard>/x");
        toggleGuide = Make("<XRController>{RightHand}/thumbstickClicked", "<Keyboard>/g");
        recallRight.performed += _ => Recall(rightHand);
        recallLeft.performed += _ => Recall(leftHand);
        restart.performed += _ => Restart();
        toggleGuide.performed += _ => ToggleGuide();
    }

    void OnDisable()
    {
        foreach (var a in new[] { recallRight, recallLeft, restart, toggleGuide })
            a?.Dispose();
    }

    static InputAction Make(string xrBinding, string keyBinding)
    {
        var action = new InputAction(type: InputActionType.Button);
        action.AddBinding(xrBinding);
        action.AddBinding(keyBinding);
        action.Enable();
        return action;
    }

    /// <summary>Calls the nearest ball that nobody is holding to float in front of the given hand.</summary>
    public void Recall(NearFarInteractor hand)
    {
        if (hand == null || !hand.isActiveAndEnabled || hand.hasSelection)
            return;
        Basketball nearest = null;
        float best = float.MaxValue;
        foreach (var ball in FindObjectsByType<Basketball>(FindObjectsSortMode.None))
        {
            if (ball.IsHeld)
                continue;
            float d = Vector3.Distance(ball.transform.position, hand.transform.position);
            if (d < best)
            {
                best = d;
                nearest = ball;
            }
        }
        if (nearest == null)
            return;
        nearest.FlyToHand(hand.transform);
        if (recallSound != null)
        {
            recallSound.transform.position = hand.transform.position;
            recallSound.Play();
        }
    }

    void Restart()
    {
        var game = ScoreManager.Instance;
        if (game != null)
            game.Restart();
    }

    void ToggleGuide()
    {
        var game = ScoreManager.Instance;
        if (game != null)
            game.GuideAlwaysOn = !game.GuideAlwaysOn;
    }
}
