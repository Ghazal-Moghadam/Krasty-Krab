using System;
using UnityEngine;

/// <summary>
/// One configurable customer appearance. Assign controllers/sprites in the Inspector —
/// no code changes needed to add more skins.
/// </summary>
[Serializable]
public class CustomerSkinDefinition
{
    [Tooltip("Stable id used when restoring customers across Restaurant/Kitchen loads. Defaults to Skin Name if empty.")]
    public string skinId;

    [Tooltip("Display name shown in the Inspector list.")]
    public string skinName;

    [Header("Animator Controllers")]
    [Tooltip("Controller used while idle / sitting / paying. Also the fallback for any missing controller.")]
    public RuntimeAnimatorController idleController;

    [Tooltip("Controller used while walking. Leave empty to reuse Idle.")]
    public RuntimeAnimatorController walkController;

    [Tooltip("Optional controller used while eating. Leave empty to reuse Idle.")]
    public RuntimeAnimatorController eatingController;

    [Header("Visual References")]
    [Tooltip("Optional default / preview sprite applied to the Visuals SpriteRenderer when this skin is selected.")]
    public Sprite previewSprite;

    [Tooltip("Optional body sprite. If set, overrides Preview Sprite on apply.")]
    public Sprite bodySprite;

    [Header("Scale")]
    [Tooltip("Local scale applied to the Visuals transform. Use (1,1,1) to keep the prefab size.")]
    public Vector3 visualScale = Vector3.one;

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
        || bodySprite != null;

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
