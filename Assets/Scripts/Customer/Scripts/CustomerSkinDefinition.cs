using System;
using UnityEngine;

/// <summary>
/// One configurable customer appearance. Assign controllers/sprites/clips in the Inspector —
/// no code changes needed to add more skins.
/// </summary>
[Serializable]
public class CustomerSkinDefinition
{
    [Tooltip("Stable id used when restoring customers across Restaurant/Kitchen loads. Defaults to Skin Name if empty.")]
    public string skinId;

    [Tooltip("Display name shown in the Inspector list.")]
    public string skinName;

    [Header("Animator Controller (gameplay)")]
    [Tooltip("Controller applied to the customer Visuals Animator. Must contain Idle/Walk × 4 Direction states driven by velocity + Direction.")]
    public RuntimeAnimatorController idleController;

    [Tooltip("Optional separate walk controller. Leave empty to reuse the gameplay controller above (Patrick-style).")]
    public RuntimeAnimatorController walkController;

    [Tooltip("Optional eating controller. Leave empty to reuse the gameplay controller.")]
    public RuntimeAnimatorController eatingController;

    [Header("Four-Direction Idle Clips")]
    [Tooltip("Idle facing down (Direction = 0). Standalone .anim under Assets/Animations/Customer/Skins/<Skin>/ — open in Window → Animation to edit frames.")]
    public AnimationClip idleDownClip;

    [Tooltip("Idle facing up (Direction = 1).")]
    public AnimationClip idleUpClip;

    [Tooltip("Idle facing left (Direction = 2).")]
    public AnimationClip idleLeftClip;

    [Tooltip("Idle facing right (Direction = 3).")]
    public AnimationClip idleRightClip;

    [Header("Four-Direction Walk Clips")]
    [Tooltip("Walk facing down (Direction = 0, velocity > 0).")]
    public AnimationClip walkDownClip;

    [Tooltip("Walk facing up (Direction = 1, velocity > 0).")]
    public AnimationClip walkUpClip;

    [Tooltip("Walk facing left (Direction = 2, velocity > 0).")]
    public AnimationClip walkLeftClip;

    [Tooltip("Walk facing right (Direction = 3, velocity > 0).")]
    public AnimationClip walkRightClip;

    [Header("Visual References")]
    [Tooltip("Optional default / preview sprite applied to the Visuals SpriteRenderer when this skin is selected.")]
    public Sprite previewSprite;

    [Tooltip("Optional body sprite. If set, overrides Preview Sprite on apply.")]
    public Sprite bodySprite;

    [Header("Scale")]
    [Tooltip("Local scale applied to the Visuals transform. Use (1,1,1) to keep the prefab size.")]
    public Vector3 visualScale = Vector3.one;

    [Header("Special Customer")]
    [Tooltip("Multiplies order TotalPrice at cashier payment. 1 = normal, 2 = Patrick. Ignored when Does Not Pay is set.")]
    [Min(1f)]
    public float paymentMultiplier = 1f;

    [Tooltip("Owner / complimentary visit: cashier completes with $0 and no money change (e.g. Mr. Krab).")]
    public bool doesNotPay;

    public string ResolvedId
    {
        get
        {
            if (!string.IsNullOrEmpty(skinId))
                return skinId;
            if (!string.IsNullOrEmpty(skinName))
                return skinName;
            return string.Empty;
        }
    }

    public bool IsConfigured =>
        idleController != null
        || walkController != null
        || eatingController != null
        || previewSprite != null
        || bodySprite != null
        || idleDownClip != null
        || walkDownClip != null;

    public RuntimeAnimatorController ResolveIdleController()
    {
        if (idleController != null)
            return idleController;
        if (walkController != null)
            return walkController;
        return eatingController;
    }

    public RuntimeAnimatorController ResolveWalkController()
    {
        if (walkController != null)
            return walkController;
        return ResolveIdleController();
    }

    public RuntimeAnimatorController ResolveEatingController()
    {
        if (eatingController != null)
            return eatingController;
        return ResolveIdleController();
    }

    public Sprite ResolveBodySprite()
    {
        if (bodySprite != null)
            return bodySprite;
        return previewSprite;
    }
}
