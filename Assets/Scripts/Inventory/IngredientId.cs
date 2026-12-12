/// <summary>
/// Stable ids for kitchen ingredients and prepared products tracked by inventory.
/// Values are serialized in assets and scenes; append new ids, never renumber.
/// </summary>
public enum IngredientId
{
    Tomato = 0,
    Lettuce = 1,
    Cheese = 2,
    BurgerBun = 3,
    Potato = 4,
    BurgerPatty = 5,
    Soda = 6,
    FrenchFries = 7,
    /// <summary>Removed from gameplay; enum value retained for serialization stability.</summary>
    Ketchup = 8,
    /// <summary>Removed from gameplay; enum value retained for serialization stability.</summary>
    Mustard = 9,
    Plate = 10,
    /// <summary>Fully assembled Krabby Patty (bun, cooked patty, cheese, lettuce, chopped tomato).</summary>
    AssembledBurger = 11
}
