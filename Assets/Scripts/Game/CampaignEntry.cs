/// <summary>
/// One-shot boot flag so Main Menu can request a fresh campaign without
/// creating GameSession/LevelDirector before Restaurant loads.
/// Consumed exactly once by LevelDirector.TryApplyPendingStartNewGame
/// (from Start and/or Restaurant sceneLoaded).
/// </summary>
public static class CampaignEntry
{
    public static bool PendingStartNewGame { get; private set; }
    public static bool PendingContinueSave { get; private set; }

    public static void RequestStartNewGame()
    {
        PendingStartNewGame = true;
        PendingContinueSave = false;
    }

    public static void RequestContinueFromSave()
    {
        PendingContinueSave = true;
        PendingStartNewGame = false;
    }

    public static bool ConsumePendingContinueSave()
    {
        if (!PendingContinueSave)
            return false;
        PendingContinueSave = false;
        return true;
    }

    public static bool ConsumePendingStartNewGame()
    {
        if (!PendingStartNewGame)
            return false;

        PendingStartNewGame = false;
        return true;
    }

    /// <summary>Clears a pending request without starting a campaign.</summary>
    public static void ClearPendingStartNewGame()
    {
        PendingStartNewGame = false;
    }

#if UNITY_EDITOR
    /// <summary>Test/helper only — clears a pending request without starting a campaign.</summary>
    public static void ClearPendingForTests()
    {
        PendingStartNewGame = false;
    }
#endif
}
