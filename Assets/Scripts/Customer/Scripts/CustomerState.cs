public enum CustomerState
{
    Entering,
    SearchingForTable,
    MovingToTable,
    Sitting,
    WaitingForOrderRegistration,
    PlacingOrder,
    WaitingForFood,
    ReceivingFood,
    /// <summary>Seated at the table eating after the order was delivered.</summary>
    Eating,
    /// <summary>Left the table and is walking to Squidward to pay.</summary>
    WalkingToCashier,
    /// <summary>In the cashier queue / waiting for an open payment slot.</summary>
    WaitingAtCashier,
    Paying,
    Dissatisfied,
    Leaving
}
