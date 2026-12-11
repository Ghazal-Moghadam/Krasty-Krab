using System.Text;
using UnityEngine;

/// <summary>
/// Assembles a Krabby Patty on the bun/cheese worktop.
/// Mandatory: bun, cooked patty, cheese, washed lettuce, chopped tomato, clean plate.
/// Optional: ketchup OR mustard (one unit).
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
    [SerializeField] private Vector3 previewScale = new Vector3(0.4f, 0.4f, 0.4f);

    private SpriteRenderer previewRenderer;
    private float lastAssembleUnscaled = -999f;

    public float InteractRadius => interactRadius;

    private void Awake()
    {
        EnsurePreview();
    }

    public AssembleResult TryAssemble(bool useKetchup, bool useMustard, out string missingMessage)
    {
        missingMessage = null;

        // Debounce repeated taps from the same frame / double UI events.
        if (Time.unscaledTime - lastAssembleUnscaled < 0.15f)
            return AssembleResult.Busy;

        if (useKetchup && useMustard)
            useMustard = false;

        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        if (carry == null)
        {
            missingMessage = "No carry inventory";
            return AssembleResult.MissingIngredients;
        }

        if (!ValidateMandatory(carry, out missingMessage))
            return AssembleResult.MissingIngredients;

        if (useKetchup && !carry.Has(IngredientId.Ketchup, IngredientState.Raw))
        {
            missingMessage = "Need ketchup";
            return AssembleResult.MissingIngredients;
        }

        if (useMustard && !carry.Has(IngredientId.Mustard, IngredientState.Raw))
        {
            missingMessage = "Need mustard";
            return AssembleResult.MissingIngredients;
        }

        // Assembled burger is net: remove many, add one. Need room only if carry is completely full
        // after removals — removals free capacity first.
        if (!ConsumeMandatory(carry))
        {
            missingMessage = "Could not consume ingredients";
            return AssembleResult.MissingIngredients;
        }

        if (useKetchup)
            carry.TryRemove(IngredientId.Ketchup, 1, IngredientState.Raw);
        if (useMustard)
            carry.TryRemove(IngredientId.Mustard, 1, IngredientState.Raw);

        // Plate was consumed into the plated burger; track it until the customer leaves.
        DirtyPlateTracker.EnsureExists();

        if (!carry.TryAdd(IngredientId.AssembledBurger, 1, IngredientState.Cooked))
        {
            RefundMandatory(carry, useKetchup, useMustard);
            missingMessage = "Hands full!";
            return AssembleResult.CarryFull;
        }

        lastAssembleUnscaled = Time.unscaledTime;
        FlashPreview();
        return AssembleResult.Assembled;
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

        bool hasCleanPlate = carry.Has(IngredientId.Plate, IngredientState.Raw)
            || carry.Has(IngredientId.Plate, IngredientState.Washed);
        if (!hasCleanPlate)
        {
            if (missing.Length > 0)
                missing.Append(", ");
            missing.Append("clean plate");
        }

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

        if (carry.TryRemove(IngredientId.Plate, 1, IngredientState.Washed)
            || carry.TryRemove(IngredientId.Plate, 1, IngredientState.Raw))
            return true;

        carry.TryAdd(IngredientId.BurgerBun, 1, IngredientState.Raw);
        carry.TryAdd(IngredientId.BurgerPatty, 1, IngredientState.Cooked);
        carry.TryAdd(IngredientId.Cheese, 1, IngredientState.Raw);
        carry.TryAdd(IngredientId.Lettuce, 1, IngredientState.Washed);
        carry.TryAdd(IngredientId.Tomato, 1, IngredientState.Chopped);
        return false;
    }

    private static void RefundMandatory(PlayerCarryInventory carry, bool ketchup, bool mustard)
    {
        carry.TryAdd(IngredientId.BurgerBun, 1, IngredientState.Raw);
        carry.TryAdd(IngredientId.BurgerPatty, 1, IngredientState.Cooked);
        carry.TryAdd(IngredientId.Cheese, 1, IngredientState.Raw);
        carry.TryAdd(IngredientId.Lettuce, 1, IngredientState.Washed);
        carry.TryAdd(IngredientId.Tomato, 1, IngredientState.Chopped);
        carry.TryAdd(IngredientId.Plate, 1, IngredientState.Raw);
        if (ketchup)
            carry.TryAdd(IngredientId.Ketchup, 1, IngredientState.Raw);
        if (mustard)
            carry.TryAdd(IngredientId.Mustard, 1, IngredientState.Raw);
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
