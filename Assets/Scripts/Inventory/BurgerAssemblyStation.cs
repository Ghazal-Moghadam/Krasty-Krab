using System.Text;
using UnityEngine;

/// <summary>
/// Assembles a Krabby Patty on the bun/cheese worktop.
/// Mandatory: bun, cooked patty, cheese, washed lettuce, chopped tomato.
/// Clean plate is required at customer delivery, not during assembly.
/// </summary>
public class BurgerAssemblyStation : MonoBehaviour
{
    public enum AssembleResult
    {
        Assembled,
        MissingIngredients,
        CarryFull,
        Busy
    }

    [SerializeField, Min(0.1f)] private float interactRadius = 1.2f;
    [SerializeField] private Vector3 previewOffset = new Vector3(0f, 0.9f, 0f);
    [SerializeField] private Vector3 previewScale = new Vector3(0.14f, 0.14f, 0.14f);

    private SpriteRenderer previewRenderer;
    private float lastAssembleUnscaled = -999f;

    public float InteractRadius => interactRadius;

    private void Awake()
    {
        EnsurePreview();
    }

    public AssembleResult TryAssemble(out string missingMessage)
    {
        return TryAssemble(InventoryStock.EnsureExists().Carry, out missingMessage);
    }

    /// <summary>
    /// Assembles using a specific carry inventory (player or assistant).
    /// </summary>
    public AssembleResult TryAssemble(PlayerCarryInventory carry, out string missingMessage)
    {
        missingMessage = null;

        if (Time.unscaledTime - lastAssembleUnscaled < 0.15f)
            return AssembleResult.Busy;

        if (carry == null)
        {
            missingMessage = "No carry inventory";
            return AssembleResult.MissingIngredients;
        }

        if (!ValidateMandatory(carry, out missingMessage))
            return AssembleResult.MissingIngredients;

        // Clean plates are inventory items separate from the assembled burger.
        // Capture plate counts so assembly can never silently consume them.
        int platesRawBefore = carry.GetQuantity(IngredientId.Plate, IngredientState.Raw);
        int platesWashedBefore = carry.GetQuantity(IngredientId.Plate, IngredientState.Washed);
        int platesDirtyBefore = carry.GetQuantity(IngredientId.Plate, IngredientState.Dirty);

        if (!ConsumeMandatory(carry))
        {
            missingMessage = "Could not consume ingredients";
            return AssembleResult.MissingIngredients;
        }

        if (!carry.TryAdd(IngredientId.AssembledBurger, 1, IngredientState.Cooked))
        {
            RefundMandatory(carry);
            missingMessage = "Hands full!";
            return AssembleResult.CarryFull;
        }

        // Hard guard: restore any plate that was incorrectly removed.
        RestorePlateCount(carry, IngredientState.Raw, platesRawBefore);
        RestorePlateCount(carry, IngredientState.Washed, platesWashedBefore);
        RestorePlateCount(carry, IngredientState.Dirty, platesDirtyBefore);

        lastAssembleUnscaled = Time.unscaledTime;
        FlashPreview();
        return AssembleResult.Assembled;
    }

    private static void RestorePlateCount(PlayerCarryInventory carry, IngredientState state, int expected)
    {
        if (carry == null)
            return;

        int current = carry.GetQuantity(IngredientId.Plate, state);
        if (current < expected)
            carry.TryAdd(IngredientId.Plate, expected - current, state);
        else if (current > expected)
            carry.TryRemove(IngredientId.Plate, current - expected, state);
    }

    /// <summary>Legacy signature kept so old callers compile; sauces are ignored.</summary>
    public AssembleResult TryAssemble(bool useKetchup, bool useMustard, out string missingMessage)
    {
        return TryAssemble(out missingMessage);
    }

    public static bool ValidateMandatory(PlayerCarryInventory carry, out string missingMessage)
    {
        missingMessage = null;
        if (carry == null)
        {
            missingMessage = "No carry inventory";
            return false;
        }

        StringBuilder missing = new StringBuilder();
        AppendMissing(missing, carry, IngredientId.BurgerBun, IngredientState.Raw, "bun");
        AppendMissing(missing, carry, IngredientId.BurgerPatty, IngredientState.Cooked, "cooked patty");
        AppendMissing(missing, carry, IngredientId.Cheese, IngredientState.Raw, "cheese");
        AppendMissing(missing, carry, IngredientId.Lettuce, IngredientState.Washed, "washed lettuce");
        AppendMissing(missing, carry, IngredientId.Tomato, IngredientState.Chopped, "chopped tomato");

        if (missing.Length == 0)
            return true;

        missingMessage = "Need " + missing;
        return false;
    }

    private static void AppendMissing(
        StringBuilder missing,
        PlayerCarryInventory carry,
        IngredientId id,
        IngredientState state,
        string label)
    {
        if (carry.Has(id, state))
            return;
        if (missing.Length > 0)
            missing.Append(", ");
        missing.Append(label);
    }

    private static bool ConsumeMandatory(PlayerCarryInventory carry)
    {
        // Never touch Plate here — plate is only consumed on successful burger delivery.
        if (!carry.TryRemove(IngredientId.BurgerBun, 1, IngredientState.Raw))
            return false;
        if (!carry.TryRemove(IngredientId.BurgerPatty, 1, IngredientState.Cooked))
        {
            carry.TryAdd(IngredientId.BurgerBun, 1, IngredientState.Raw);
            return false;
        }

        if (!carry.TryRemove(IngredientId.Cheese, 1, IngredientState.Raw))
        {
            carry.TryAdd(IngredientId.BurgerBun, 1, IngredientState.Raw);
            carry.TryAdd(IngredientId.BurgerPatty, 1, IngredientState.Cooked);
            return false;
        }

        if (!carry.TryRemove(IngredientId.Lettuce, 1, IngredientState.Washed))
        {
            carry.TryAdd(IngredientId.BurgerBun, 1, IngredientState.Raw);
            carry.TryAdd(IngredientId.BurgerPatty, 1, IngredientState.Cooked);
            carry.TryAdd(IngredientId.Cheese, 1, IngredientState.Raw);
            return false;
        }

        if (!carry.TryRemove(IngredientId.Tomato, 1, IngredientState.Chopped))
        {
            carry.TryAdd(IngredientId.BurgerBun, 1, IngredientState.Raw);
            carry.TryAdd(IngredientId.BurgerPatty, 1, IngredientState.Cooked);
            carry.TryAdd(IngredientId.Cheese, 1, IngredientState.Raw);
            carry.TryAdd(IngredientId.Lettuce, 1, IngredientState.Washed);
            return false;
        }

        return true;
    }

    private static void RefundMandatory(PlayerCarryInventory carry)
    {
        carry.TryAdd(IngredientId.BurgerBun, 1, IngredientState.Raw);
        carry.TryAdd(IngredientId.BurgerPatty, 1, IngredientState.Cooked);
        carry.TryAdd(IngredientId.Cheese, 1, IngredientState.Raw);
        carry.TryAdd(IngredientId.Lettuce, 1, IngredientState.Washed);
        carry.TryAdd(IngredientId.Tomato, 1, IngredientState.Chopped);
    }

    private void EnsurePreview()
    {
        if (previewRenderer != null)
            return;

        Transform existing = transform.Find("AssemblyPreview");
        GameObject go;
        if (existing != null)
            go = existing.gameObject;
        else
        {
            go = new GameObject("AssemblyPreview");
            go.transform.SetParent(transform, false);
        }

        go.transform.localPosition = previewOffset;
        go.transform.localScale = previewScale;
        previewRenderer = go.GetComponent<SpriteRenderer>();
        if (previewRenderer == null)
            previewRenderer = go.AddComponent<SpriteRenderer>();
        previewRenderer.sortingLayerName = "Characters";
        previewRenderer.sortingOrder = 46;
        previewRenderer.enabled = false;
    }

    private void FlashPreview()
    {
        EnsurePreview();
        IngredientData data = InventoryStock.EnsureExists().GetData(IngredientId.AssembledBurger);
        if (data == null)
            return;
        previewRenderer.sprite = data.GetIcon(IngredientState.Cooked);
        previewRenderer.color = data.GetIconTint(IngredientState.Cooked);
        previewRenderer.enabled = true;
        CancelInvoke(nameof(HidePreview));
        Invoke(nameof(HidePreview), 0.8f);
    }

    private void HidePreview()
    {
        if (previewRenderer != null)
            previewRenderer.enabled = false;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, interactRadius);
    }
#endif
}
