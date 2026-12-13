using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Bottom-center touch panel for process stations, disposal, and used-plate pickup.
/// </summary>
public class StationActionPanel : MonoBehaviour
{
    public static StationActionPanel Instance { get; private set; }

    public enum Mode
    {
        None = 0,
        Process = 1,
        Disposal = 2,
        UsedPlate = 3,
        Assembly = 4,
        Deliver = 5,
        DirtyTable = 6
    }

    [SerializeField] private Vector2 anchoredPosition = new Vector2(0f, 16f);
    [SerializeField] private Vector2 panelSize = new Vector2(348f, 144f);
    [SerializeField] private float buttonSize = 88f;
    [SerializeField] private float iconSize = 56f;
    [SerializeField] private float buttonSpacing = 10f;
    [SerializeField, Min(0f)] private float actionCooldown = 0.15f;
    [SerializeField, Min(0.2f)] private float messageDuration = 1.6f;

    private struct Entry
    {
        public IngredientId Id;
        public IngredientState State;
        public Image Icon;
        public TextMeshProUGUI Qty;
        public int RecipeIndex;
    }

    private RectTransform section;
    private RectTransform row;
    private TextMeshProUGUI hintLabel;
    private TextMeshProUGUI messageLabel;
    private readonly List<Entry> entries = new List<Entry>();
    private Mode mode;
    private ProcessStation processStation;
    private BurgerAssemblyStation assemblyStation;
    private DisposalStation disposalStation;
    private UsedPlatePickup usedPlate;
    private CustomerController deliverCustomer;
    private DirtyTableSpot dirtyTable;
    private float nextActionTime;
    private int lastActionFrame = -1;
    private float messageHideTime;
    private bool hooked;

    public bool IsOpen => section != null && section.gameObject.activeSelf && mode != Mode.None;
    public Mode CurrentMode => mode;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        EnsureLayout();
        Hide();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        Hook();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        Unhook();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (messageLabel != null && messageLabel.gameObject.activeSelf && Time.unscaledTime >= messageHideTime)
            messageLabel.gameObject.SetActive(false);

        if (mode == Mode.Process && processStation == null)
            Hide();
        else if (mode == Mode.Assembly && assemblyStation == null)
            Hide();
        else if (mode == Mode.Disposal && disposalStation == null)
            Hide();
        else if (mode == Mode.UsedPlate && usedPlate == null)
            Hide();
        else if (mode == Mode.Deliver && (deliverCustomer == null || !deliverCustomer.IsWaitingForFood))
            Hide();
        else if (mode == Mode.DirtyTable && dirtyTable == null)
            Hide();
        else if (IsOpen)
            RefreshProcessHint();
    }

    public void ShowProcess(ProcessStation station)
    {
        EnsureLayout();
        mode = Mode.Process;
        processStation = station;
        assemblyStation = null;
        disposalStation = null;
        usedPlate = null;
        deliverCustomer = null;
        dirtyTable = null;
        if (StorageCollectPanel.Instance != null)
            StorageCollectPanel.Instance.Hide();
        RebuildProcessEntries();
        section.gameObject.SetActive(true);
        Refresh();
    }

    public void ShowAssembly(BurgerAssemblyStation station)
    {
        EnsureLayout();
        mode = Mode.Assembly;
        assemblyStation = station;
        processStation = null;
        disposalStation = null;
        usedPlate = null;
        deliverCustomer = null;
        dirtyTable = null;
        if (StorageCollectPanel.Instance != null)
            StorageCollectPanel.Instance.Hide();
        RebuildAssemblyEntries();
        section.gameObject.SetActive(true);
        Refresh();
    }

    public void ShowDisposal(DisposalStation station)
    {
        EnsureLayout();
        mode = Mode.Disposal;
        disposalStation = station;
        processStation = null;
        assemblyStation = null;
        usedPlate = null;
        deliverCustomer = null;
        dirtyTable = null;
        if (StorageCollectPanel.Instance != null)
            StorageCollectPanel.Instance.Hide();
        RebuildDisposalEntries();
        section.gameObject.SetActive(true);
        Refresh();
    }

    public void ShowUsedPlate(UsedPlatePickup pickup)
    {
        EnsureLayout();
        mode = Mode.UsedPlate;
        usedPlate = pickup;
        processStation = null;
        assemblyStation = null;
        disposalStation = null;
        deliverCustomer = null;
        dirtyTable = null;
        if (StorageCollectPanel.Instance != null)
            StorageCollectPanel.Instance.Hide();
        RebuildUsedPlateEntries();
        section.gameObject.SetActive(true);
        Refresh();
    }

    public void ShowDeliver(CustomerController customer)
    {
        EnsureLayout();
        mode = Mode.Deliver;
        deliverCustomer = customer;
        processStation = null;
        assemblyStation = null;
        disposalStation = null;
        usedPlate = null;
        dirtyTable = null;
        if (StorageCollectPanel.Instance != null)
            StorageCollectPanel.Instance.Hide();
        RebuildDeliverEntries();
        section.gameObject.SetActive(true);
        Refresh();
    }

    public void ShowDirtyTable(DirtyTableSpot spot)
    {
        EnsureLayout();
        mode = Mode.DirtyTable;
        dirtyTable = spot;
        processStation = null;
        assemblyStation = null;
        disposalStation = null;
        usedPlate = null;
        deliverCustomer = null;
        if (StorageCollectPanel.Instance != null)
            StorageCollectPanel.Instance.Hide();
        RebuildDirtyTableEntries();
        section.gameObject.SetActive(true);
        Refresh();
    }

    public void Hide()
    {
        mode = Mode.None;
        processStation = null;
        assemblyStation = null;
        disposalStation = null;
        usedPlate = null;
        deliverCustomer = null;
        dirtyTable = null;
        if (section != null)
            section.gameObject.SetActive(false);
    }

    public void RequestAt(int index)
    {
        if (!CanAct())
            return;

        switch (mode)
        {
            case Mode.Process:
                RequestProcess(index);
                break;
            case Mode.Assembly:
                RequestAssembly(index);
                break;
            case Mode.Disposal:
                RequestDisposal(index);
                break;
            case Mode.UsedPlate:
                RequestUsedPlate();
                break;
            case Mode.Deliver:
                RequestDeliver(index);
                break;
            case Mode.DirtyTable:
                RequestCleanTable();
                break;
        }
    }

    private void RequestProcess(int index)
    {
        if (processStation == null)
            return;

        if (processStation.HasOutputReady)
        {
            IngredientId id;
            IngredientState state;
            if (!processStation.TryCollectOutput(out id, out state))
                ShowMessage("Hands full!");
            Refresh();
            return;
        }

        if (processStation.IsBusy)
        {
            ShowMessage("Station is busy");
            return;
        }

        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        ProcessStation.Recipe recipe;
        if (!processStation.TryGetEligibleRecipe(carry, index, out recipe))
            return;

        ProcessStation.StartResult result = processStation.TryStart(recipe);
        switch (result)
        {
            case ProcessStation.StartResult.Started:
                RebuildProcessEntries();
                Refresh();
                break;
            case ProcessStation.StartResult.Busy:
                ShowMessage("Station is busy");
                break;
            case ProcessStation.StartResult.MissingIngredient:
                ShowMessage("Need " + Describe(recipe.InputId, recipe.InputState));
                break;
            case ProcessStation.StartResult.OutputWaiting:
                ShowMessage("Collect finished item first");
                break;
        }
    }

    private void RequestAssembly(int index)
    {
        if (assemblyStation == null)
            return;

        string missing;
        BurgerAssemblyStation.AssembleResult result = assemblyStation.TryAssemble(out missing);
        switch (result)
        {
            case BurgerAssemblyStation.AssembleResult.Assembled:
                ShowMessage("Krabby Patty ready!");
                RebuildAssemblyEntries();
                Refresh();
                break;
            case BurgerAssemblyStation.AssembleResult.MissingIngredients:
                ShowMessage(string.IsNullOrEmpty(missing) ? "Missing ingredients" : missing);
                break;
            case BurgerAssemblyStation.AssembleResult.CarryFull:
                ShowMessage("Hands full!");
                break;
            case BurgerAssemblyStation.AssembleResult.Busy:
                break;
        }
    }

    private void RequestDisposal(int index)
    {
        if (disposalStation == null || index < 0 || index >= entries.Count)
            return;

        Entry entry = entries[index];
        DisposalStation.DisposeResult result = disposalStation.TryDisposeOne(entry.Id, entry.State, 1f);
        switch (result)
        {
            case DisposalStation.DisposeResult.Disposed:
                RebuildDisposalEntries();
                Refresh();
                break;
            case DisposalStation.DisposeResult.CannotAfford:
                ShowMessage("Need $1 to dispose");
                break;
            case DisposalStation.DisposeResult.NotAccepted:
                ShowMessage("Cannot dispose that");
                break;
            case DisposalStation.DisposeResult.NothingToDispose:
                ShowMessage("Nothing to dispose");
                break;
        }
    }

    private void RequestUsedPlate()
    {
        if (usedPlate == null)
            return;

        if (!usedPlate.TryCollect())
        {
            ShowMessage("Hands full!");
            return;
        }

        Hide();
    }

    private void RequestDeliver(int index)
    {
        if (deliverCustomer == null)
            return;

        OrderManager orders = OrderManager.Instance;
        if (orders == null)
        {
            ShowMessage("Orders unavailable");
            return;
        }

        if (index < 0 || index >= entries.Count)
            return;

        IngredientId itemId = entries[index].Id;
        if (!orders.TryDeliverItemToCustomer(deliverCustomer, itemId))
            return;

        if (deliverCustomer == null || !deliverCustomer.IsWaitingForFood)
        {
            Hide();
            return;
        }

        RebuildDeliverEntries();
        Refresh();
    }

    private void RequestCleanTable()
    {
        if (dirtyTable == null)
            return;

        DirtyTableSpot.CleanResult result = dirtyTable.TryBeginClean();
        switch (result)
        {
            case DirtyTableSpot.CleanResult.Started:
                Hide();
                break;
            case DirtyTableSpot.CleanResult.CarryFull:
                ShowMessage("Hands full! Cannot take dirty plate");
                break;
            case DirtyTableSpot.CleanResult.AlreadyClean:
                ShowMessage("Table already clean");
                Hide();
                break;
            case DirtyTableSpot.CleanResult.Busy:
                break;
        }
    }

    private bool CanAct()
    {
        if (Time.frameCount == lastActionFrame || Time.unscaledTime < nextActionTime)
            return false;
        lastActionFrame = Time.frameCount;
        nextActionTime = Time.unscaledTime + actionCooldown;
        return true;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Hide();
    }

    private void Hook()
    {
        if (hooked)
            return;
        InventoryStock stock = InventoryStock.EnsureExists();
        stock.Changed += Refresh;
        if (stock.Carry != null)
            stock.Carry.Changed += Refresh;
        hooked = true;
    }

    private void Unhook()
    {
        if (!hooked)
            return;
        InventoryStock stock = InventoryStock.Instance;
        if (stock != null)
        {
            stock.Changed -= Refresh;
            if (stock.Carry != null)
                stock.Carry.Changed -= Refresh;
        }
        hooked = false;
    }

    private void Refresh()
    {
        if (!IsOpen)
            return;

        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        for (int i = 0; i < entries.Count; i++)
        {
            int qty = 1;
            if (mode == Mode.UsedPlate)
                qty = 1;
            else if (mode == Mode.Assembly)
                qty = 1;
            else if (carry != null)
                qty = carry.GetQuantity(entries[i].Id, entries[i].State);

            entries[i].Qty.text = mode == Mode.Assembly ? "" : qty.ToString();
            IngredientData data = InventoryStock.EnsureExists().GetData(entries[i].Id);
            Color tint = data != null ? data.GetIconTint(entries[i].State) : Color.white;
            bool notReady = mode != Mode.Assembly && qty <= 0;
            if (mode == Mode.Deliver && entries[i].Id == IngredientId.AssembledBurger)
            {
                int plates = carry != null
                    ? carry.GetQuantity(IngredientId.Plate, IngredientState.Raw)
                      + carry.GetQuantity(IngredientId.Plate, IngredientState.Washed)
                    : 0;
                if (plates <= 0)
                    notReady = true;
            }

            if (notReady)
                tint = new Color(0.28f, 0.28f, 0.28f, 0.9f);
            entries[i].Icon.color = tint;

            Button btn = entries[i].Icon != null
                ? entries[i].Icon.GetComponentInParent<Button>()
                : null;
            if (btn != null && mode == Mode.Deliver)
                btn.interactable = !notReady;
        }

        RefreshProcessHint();
    }

    private void RefreshProcessHint()
    {
        if (hintLabel == null)
            return;

        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        string carryText = carry != null ? carry.TotalUnits + "/" + carry.MaxCapacity : "0/0";

        string hint;
        if (mode == Mode.Process && processStation != null)
        {
            if (processStation.HasOutputReady)
            {
                if (processStation.IsBurnt)
                    hint = "Burnt! Tap to take  -  Carry " + carryText;
                else if (processStation.IsBurnCountdownActive)
                    hint = "Ready! Collect before it burns  -  Carry " + carryText;
                else
                    hint = "Tap to take  -  Carry " + carryText;
            }
            else if (processStation.IsBusy)
                hint = VerbFor(processStation.Kind) + "ing...  -  Carry " + carryText;
            else
                hint = "Tap to " + VerbFor(processStation.Kind) + "  -  Carry " + carryText;
        }
        else if (mode == Mode.Assembly)
            hint = "Assemble Krabby Patty  -  Carry " + carryText;
        else if (mode == Mode.Disposal)
            hint = "Dispose $1 each  -  Carry " + carryText;
        else if (mode == Mode.UsedPlate)
            hint = "Tap to collect used plate  -  Carry " + carryText;
        else if (mode == Mode.Deliver)
            hint = "Tap to deliver order  -  Carry " + carryText;
        else if (mode == Mode.DirtyTable)
            hint = "Tap to clean dirty table  -  Carry " + carryText;
        else
            hint = string.Empty;

        LocalizationManager.EnsureExists().ApplyText(hintLabel, hint);
    }

    private void RebuildProcessEntries()
    {
        ClearEntries();
        if (processStation == null)
            return;

        if (processStation.HasOutputReady)
        {
            ProcessStation.Recipe recipe = processStation.ActiveRecipe;
            IngredientState takeState = processStation.IsBurnt ? IngredientState.Burnt : recipe.OutputState;
            entries.Add(CreateButton(recipe.OutputId, takeState, -1, processStation.IsBurnt ? "Burnt" : "Take"));
            section.sizeDelta = panelSize;
            return;
        }

        if (processStation.IsBusy)
        {
            section.sizeDelta = panelSize;
            return;
        }

        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        int index = 0;
        ProcessStation.Recipe recipeEntry;
        while (processStation.TryGetEligibleRecipe(carry, index, out recipeEntry))
        {
            entries.Add(CreateButton(recipeEntry.InputId, recipeEntry.InputState, index, VerbFor(processStation.Kind)));
            index++;
        }

        section.sizeDelta = panelSize;
    }

    private void RebuildDisposalEntries()
    {
        ClearEntries();
        if (disposalStation == null)
            return;

        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        if (carry == null)
            return;

        IReadOnlyList<PlayerCarryInventory.CarryStack> stacks = carry.Stacks;
        for (int i = 0; i < stacks.Count; i++)
        {
            if (!disposalStation.CanAccept(stacks[i].Id, stacks[i].State))
                continue;
            entries.Add(CreateButton(stacks[i].Id, stacks[i].State, i, "Toss"));
        }

        section.sizeDelta = panelSize;
    }

    private void RebuildUsedPlateEntries()
    {
        ClearEntries();
        entries.Add(CreateButton(IngredientId.Plate, IngredientState.Dirty, 0, "Take"));
        section.sizeDelta = panelSize;
    }

    private void RebuildAssemblyEntries()
    {
        ClearEntries();
        entries.Add(CreateButton(IngredientId.AssembledBurger, IngredientState.Cooked, 0, "Assemble"));
        section.sizeDelta = panelSize;
    }

    private void RebuildDeliverEntries()
    {
        ClearEntries();
        if (deliverCustomer == null)
            return;

        OrderManager orders = OrderManager.Instance;
        CustomerOrder order = orders != null ? orders.GetOrderForCustomerId(deliverCustomer.CustomerId) : null;
        if (order == null)
            return;

        // Show one delivery button per outstanding menu item type (burger / soda / fries).
        if (order.GetOutstandingQuantity("krabby_patty") > 0)
            entries.Add(CreateButton(IngredientId.AssembledBurger, IngredientState.Cooked, 0, "Deliver"));
        if (order.GetOutstandingQuantity("seafoam_soda") > 0)
            entries.Add(CreateButton(IngredientId.Soda, IngredientState.Raw, 1, "Deliver"));
        if (order.GetOutstandingQuantity("coral_fries") > 0)
            entries.Add(CreateButton(IngredientId.FrenchFries, IngredientState.Cooked, 2, "Deliver"));

        // Widen the panel slightly when multiple delivery buttons are shown.
        float width = Mathf.Max(panelSize.x, 24f + entries.Count * (buttonSize + buttonSpacing));
        section.sizeDelta = new Vector2(width, panelSize.y);
    }

    private void RebuildDirtyTableEntries()
    {
        ClearEntries();
        entries.Add(CreateButton(IngredientId.Plate, IngredientState.Dirty, 0, "Clean"));
        section.sizeDelta = panelSize;
    }

    private void ClearEntries()
    {
        for (int i = row.childCount - 1; i >= 0; i--)
            Destroy(row.GetChild(i).gameObject);
        entries.Clear();
    }

    private Entry CreateButton(IngredientId id, IngredientState state, int recipeIndex, string verb)
    {
        IngredientData data = InventoryStock.EnsureExists().GetData(id);
        GameObject go = new GameObject(id + "_" + state + "Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(row, false);
        LayoutElement le = go.GetComponent<LayoutElement>();
        le.preferredWidth = buttonSize;
        le.preferredHeight = buttonSize;

        Image bg = go.GetComponent<Image>();
        bg.color = new Color(1f, 1f, 1f, 0.16f);
        Button button = go.GetComponent<Button>();
        button.targetGraphic = bg;
        int captured = entries.Count;
        button.onClick.AddListener(() => RequestAt(captured));

        GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconGo.transform.SetParent(go.transform, false);
        RectTransform iconRt = iconGo.GetComponent<RectTransform>();
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 1f);
        iconRt.pivot = new Vector2(0.5f, 1f);
        iconRt.anchoredPosition = new Vector2(0f, -6f);
        iconRt.sizeDelta = new Vector2(iconSize, iconSize);
        Image icon = iconGo.GetComponent<Image>();
        icon.sprite = data != null ? data.GetIcon(state) : null;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        icon.color = data != null ? data.GetIconTint(state) : Color.white;

        TextMeshProUGUI qty = CreateLabel(go.transform, "Qty", "0", 16f);
        RectTransform qtyRt = qty.rectTransform;
        qtyRt.anchorMin = new Vector2(0f, 0f);
        qtyRt.anchorMax = new Vector2(1f, 0f);
        qtyRt.pivot = new Vector2(0.5f, 0f);
        qtyRt.anchoredPosition = new Vector2(0f, 2f);
        qtyRt.sizeDelta = new Vector2(0f, 20f);

        TextMeshProUGUI stateLabel = CreateLabel(go.transform, "State", ShortState(state), 12f);
        RectTransform stateRt = stateLabel.rectTransform;
        stateRt.anchorMin = new Vector2(0f, 0f);
        stateRt.anchorMax = new Vector2(1f, 0f);
        stateRt.pivot = new Vector2(0.5f, 0f);
        stateRt.anchoredPosition = new Vector2(0f, 20f);
        stateRt.sizeDelta = new Vector2(0f, 14f);

        return new Entry { Id = id, State = state, Icon = icon, Qty = qty, RecipeIndex = recipeIndex };
    }

    private void ShowMessage(string text)
    {
        if (messageLabel == null)
            return;
        messageLabel.text = text;
        messageLabel.gameObject.SetActive(true);
        messageHideTime = Time.unscaledTime + messageDuration;
    }

    private void EnsureLayout()
    {
        if (section != null)
            return;

        RectTransform safe = FindSafeParent();
        Transform stale = safe.Find("StationActionSection");
        if (stale != null)
            DestroyImmediate(stale.gameObject);

        GameObject sectionGo = new GameObject("StationActionSection", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        sectionGo.transform.SetParent(safe, false);
        section = sectionGo.GetComponent<RectTransform>();
        section.anchorMin = section.anchorMax = new Vector2(0.5f, 0f);
        section.pivot = new Vector2(0.5f, 0f);
        section.anchoredPosition = anchoredPosition;
        section.sizeDelta = panelSize;
        Image bg = sectionGo.GetComponent<Image>();
        bg.color = new Color(0.1f, 0.12f, 0.08f, 0.9f);
        bg.raycastTarget = false;

        hintLabel = CreateLabel(section, "Hint", "Tap to use", 15f);
        RectTransform hintRt = hintLabel.rectTransform;
        hintRt.anchorMin = new Vector2(0f, 1f);
        hintRt.anchorMax = new Vector2(1f, 1f);
        hintRt.pivot = new Vector2(0.5f, 1f);
        hintRt.anchoredPosition = new Vector2(0f, -4f);
        hintRt.sizeDelta = new Vector2(-12f, 22f);

        GameObject rowGo = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        rowGo.transform.SetParent(section, false);
        row = rowGo.GetComponent<RectTransform>();
        row.anchorMin = Vector2.zero;
        row.anchorMax = Vector2.one;
        row.offsetMin = new Vector2(12f, 8f);
        row.offsetMax = new Vector2(-12f, -30f);
        HorizontalLayoutGroup layout = rowGo.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = buttonSpacing;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        messageLabel = CreateLabel(section, "Message", "", 20f);
        messageLabel.color = new Color(1f, 0.85f, 0.3f, 1f);
        messageLabel.fontStyle = FontStyles.Bold;
        RectTransform msgRt = messageLabel.rectTransform;
        msgRt.anchorMin = new Vector2(0f, 1f);
        msgRt.anchorMax = new Vector2(1f, 1f);
        msgRt.pivot = new Vector2(0.5f, 0f);
        msgRt.anchoredPosition = new Vector2(0f, 6f);
        msgRt.sizeDelta = new Vector2(200f, 28f);
        messageLabel.gameObject.SetActive(false);
    }

    private RectTransform FindSafeParent()
    {
        Transform safe = transform.Find("SafeArea");
        if (safe != null)
            return safe as RectTransform;

        SafeAreaFitter fitter = GetComponentInChildren<SafeAreaFitter>(true);
        if (fitter != null)
            return fitter.transform as RectTransform;

        return transform as RectTransform;
    }

    private static string VerbFor(ProcessStation.StationKind kind)
    {
        // Busy template appends "ing"; keep lowercase English verb stems.
        switch (kind)
        {
            case ProcessStation.StationKind.Wash: return "wash";
            case ProcessStation.StationKind.Chop: return "chop";
            case ProcessStation.StationKind.Cook: return "cook";
            case ProcessStation.StationKind.Fry: return "fry";
            default: return "use";
        }
    }

    private static string ShortState(IngredientState state)
    {
        switch (state)
        {
            case IngredientState.Raw: return "raw";
            case IngredientState.Washed: return "washed";
            case IngredientState.Chopped: return "chopped";
            case IngredientState.Cooked: return "cooked";
            case IngredientState.Burnt: return "burnt";
            case IngredientState.Dirty: return "used";
            default: return state.ToString();
        }
    }

    private static string Describe(IngredientId id, IngredientState state)
    {
        IngredientData data = InventoryStock.EnsureExists().GetData(id);
        string name = data != null ? data.DisplayName : id.ToString();
        return ShortState(state) + " " + name;
    }

    private static TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
        return tmp;
    }
}
