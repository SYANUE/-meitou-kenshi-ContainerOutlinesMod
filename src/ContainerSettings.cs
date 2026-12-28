using Meitou.Modding;

namespace ContainerOutlines;

/// <summary>
/// The mod's rows on the Settings screen's Mods page.
/// </summary>
public sealed class ContainerSettings
{
    bool _lockedRareRed;

    /// <summary>
    /// Off (default): a container holding a rare item is outlined gold even when it is locked. On: a locked container is always outlined red,
    /// rare item or not.
    /// </summary>
    [Setting("Locked rare containers turn red",
        Hint = "Off (default): a container with a rare item is outlined gold even when locked. On: every locked container is outlined red, rare or not. "
               + "Applies at once.")]
    public bool LockedRareRed
    {
        get => _lockedRareRed;
        set => _lockedRareRed = value;
    }

    int _rarePrice = 5000;

    /// <summary>
    /// An item whose player sale price per unit reaches this many cats counts as rare. Default 5000.
    /// </summary>
    [Setting("Rare by price from (cats)",
        Hint = "An item whose player sale price per unit (the game's own sell price, without a particular trader's modifier) reaches this many cats "
               + "counts as rare. Default 5000. Applies at once.",
        Min = 0, Max = 100000, Step = 500)]
    public int RarePrice
    {
        get => _rarePrice;
        set => _rarePrice = value;
    }
}
