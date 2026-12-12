using UnityEngine;

/// <summary>
/// Applies a <see cref="CustomerSkinDefinition"/> to the shared Customer Visuals
/// (SpriteRenderer + Animator). One prefab, many skins.
/// </summary>
public class CustomerSkinApplier : MonoBehaviour
{
    public enum VisualMode
    {
        Idle = 0,
        Walk = 1,
        Eating = 2
    }

    [Header("Visual Targets (auto-resolved from Visuals child if empty)")]
    [SerializeField] private Transform visualsRoot;
    [SerializeField] private SpriteRenderer bodyRenderer;
    [SerializeField] private Animator animator;

    private CustomerSkinDefinition activeSkin;
    private string activeSkinId = "";
    private VisualMode currentMode = VisualMode.Idle;
    private Vector3 defaultVisualScale = Vector3.one;
    private bool hasDefaultScale;
    private bool eating;

    public string ActiveSkinId => activeSkinId;
    public CustomerSkinDefinition ActiveSkin => activeSkin;
    public Animator Animator => animator;
    public SpriteRenderer BodyRenderer => bodyRenderer;
    public bool HasSkin => activeSkin != null && !string.IsNullOrEmpty(activeSkinId);

    private void Awake()
    {
        EnsureVisualRefs();
        CacheDefaultScale();
    }

    public void EnsureVisualRefs()
    {
        if (visualsRoot == null)
        {
            visualsRoot = transform.Find("Visuals");
            if (visualsRoot == null)
                visualsRoot = transform.Find("Visual");
        }

        if (visualsRoot != null)
        {
            if (bodyRenderer == null)
                bodyRenderer = visualsRoot.GetComponent<SpriteRenderer>();
            if (animator == null)
                animator = visualsRoot.GetComponent<Animator>();
        }

        if (bodyRenderer == null)
            bodyRenderer = GetComponentInChildren<SpriteRenderer>(true);
        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);
    }

    public bool ApplySkin(CustomerSkinDefinition skin)
    {
        EnsureVisualRefs();
        CacheDefaultScale();

        if (skin == null || !skin.IsConfigured)
            return false;

        activeSkin = skin;
        activeSkinId = skin.ResolvedId;

        Sprite body = skin.ResolveBodySprite();
        if (bodyRenderer != null && body != null)
            bodyRenderer.sprite = body;

        if (visualsRoot != null)
        {
            Vector3 scale = skin.visualScale;
            if (scale == Vector3.zero)
                scale = Vector3.one;
            visualsRoot.localScale = scale;
        }

        currentMode = VisualMode.Idle;
        ApplyControllerForMode(currentMode, force: true);
        return true;
    }

    public bool ApplySkinById(CustomerSpawner spawner, string skinId)
    {
        if (spawner == null || string.IsNullOrEmpty(skinId))
            return false;

        CustomerSkinDefinition skin;
        if (!spawner.TryGetSkin(skinId, out skin))
            return false;

        return ApplySkin(skin);
    }

    /// <summary>Called by movement each frame: walking vs idle/sitting.</summary>
    public void SetLocomotion(bool isWalking)
    {
        if (eating)
            return;

        VisualMode next = isWalking ? VisualMode.Walk : VisualMode.Idle;
        if (next == currentMode)
            return;

        currentMode = next;
        ApplyControllerForMode(currentMode, force: false);
    }

    /// <summary>Called by CustomerController when the eating phase starts/ends.</summary>
    public void SetEating(bool isEating)
    {
        eating = isEating;
        VisualMode next = isEating ? VisualMode.Eating : VisualMode.Idle;
        currentMode = next;
        ApplyControllerForMode(currentMode, force: true);
    }

    private void ApplyControllerForMode(VisualMode mode, bool force)
    {
        if (animator == null || activeSkin == null)
            return;

        RuntimeAnimatorController next = null;
        switch (mode)
        {
            case VisualMode.Walk:
                next = activeSkin.ResolveWalkController();
                break;
            case VisualMode.Eating:
                next = activeSkin.ResolveEatingController();
                break;
            default:
                next = activeSkin.ResolveIdleController();
                break;
        }

        if (next == null)
            return;

        if (!force && animator.runtimeAnimatorController == next)
            return;

        // Preserve locomotion params across controller swaps when possible.
        float velocity = 0f;
        int direction = 0;
        bool sitting = false;
        bool hasVelocity = false;
        bool hasDirection = false;
        bool hasSitting = false;

        if (animator.runtimeAnimatorController != null)
        {
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.name == "velocity" && parameter.type == AnimatorControllerParameterType.Float)
                {
                    velocity = animator.GetFloat("velocity");
                    hasVelocity = true;
                }
                else if (parameter.name == "Direction" && parameter.type == AnimatorControllerParameterType.Int)
                {
                    direction = animator.GetInteger("Direction");
                    hasDirection = true;
                }
                else if (parameter.name == "isSitting" && parameter.type == AnimatorControllerParameterType.Bool)
                {
                    sitting = animator.GetBool("isSitting");
                    hasSitting = true;
                }
            }
        }

        animator.runtimeAnimatorController = next;

        if (hasVelocity)
            TrySetFloat("velocity", velocity);
        if (hasDirection)
            TrySetInteger("Direction", direction);
        if (hasSitting)
            TrySetBool("isSitting", sitting);
    }

    private void TrySetFloat(string name, float value)
    {
        if (animator == null)
            return;
        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.name == name && parameter.type == AnimatorControllerParameterType.Float)
            {
                animator.SetFloat(name, value);
                return;
            }
        }
    }

    private void TrySetInteger(string name, int value)
    {
        if (animator == null)
            return;
        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.name == name && parameter.type == AnimatorControllerParameterType.Int)
            {
                animator.SetInteger(name, value);
                return;
            }
        }
    }

    private void TrySetBool(string name, bool value)
    {
        if (animator == null)
            return;
        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.name == name && parameter.type == AnimatorControllerParameterType.Bool)
            {
                animator.SetBool(name, value);
                return;
            }
        }
    }

    private void CacheDefaultScale()
    {
        if (hasDefaultScale || visualsRoot == null)
            return;
        defaultVisualScale = visualsRoot.localScale;
        hasDefaultScale = true;
    }
}
