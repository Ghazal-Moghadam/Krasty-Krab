using UnityEngine;

/// <summary>
/// Marker + Inspector shortcuts on per-skin *_Edit.prefab assets.
/// Lets you jump to each AnimationClip from the Prefab Inspector while authoring.
/// Not used at runtime.
/// </summary>
public sealed class CustomerAnimationEditProxy : MonoBehaviour
{
    [Header("Skin")]
    public string skinId;

    public RuntimeAnimatorController animatorController;

    [Header("Idle clips (editable assets)")]
    public AnimationClip idleDown;
    public AnimationClip idleUp;
    public AnimationClip idleLeft;
    public AnimationClip idleRight;

    [Header("Walk clips (editable assets)")]
    public AnimationClip walkDown;
    public AnimationClip walkUp;
    public AnimationClip walkLeft;
    public AnimationClip walkRight;
}
