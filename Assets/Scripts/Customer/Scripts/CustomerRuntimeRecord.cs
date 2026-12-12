using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Authoritative snapshot of one customer that survives Restaurant scene unloads.
/// </summary>
[Serializable]
public class CustomerRuntimeRecord
{
    public int CustomerId;
    public string DisplayName;
    /// <summary>Selected customer skin id. Kept for the whole visit across scene loads.</summary>
    public string SkinId;
    public CustomerState State;
    public int SeatIndex = -1;
    public string SeatName;
    public string TableLabel;
    public Vector2 Position;
    public bool IsSitting;
    public bool HasRegisteredOrder;
    /// <summary>True after food was delivered with a plate; used plate drops when the customer leaves the table.</summary>
    public bool HasReceivedFood;
    /// <summary>True after the customer paid once at Squidward.</summary>
    public bool HasPaid;
    /// <summary>Seat left dirty when the customer stood up to pay. -1 if none.</summary>
    public int DirtySeatIndex = -1;
    public int OrderNumber;
    public OrderStatus OrderStatus;
    public float MaxPatienceSeconds = 120f;
    /// <summary>GameSession.GameplayTime when food-wait patience hits zero. Negative means not waiting yet.</summary>
    public float PatienceDeadlineGameplay = -1f;
    public float MaxRegistrationPatienceSeconds = 90f;
    /// <summary>GameSession.GameplayTime when registration-wait patience hits zero.</summary>
    public float RegistrationPatienceDeadlineGameplay = -1f;
    public List<OrderLineSnapshot> OrderLines = new List<OrderLineSnapshot>();
}

[Serializable]
public class OrderLineSnapshot
{
    public string ItemId;
    public int Quantity;
    public int DeliveredQuantity;
}
