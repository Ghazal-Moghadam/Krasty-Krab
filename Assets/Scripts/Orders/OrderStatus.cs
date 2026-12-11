/// <summary>
/// Lifecycle of a customer order. Only TakingOrder and Placed are used so far;
/// the rest are reserved for the kitchen, delivery and payment stages.
/// </summary>
public enum OrderStatus
{
    TakingOrder,
    Placed,
    Preparing,
    ReadyToServe,
    Delivered,
    Paid
}
