namespace ContainerOutlines;

/// <summary>
/// The mod's log: one line into the game's log (prefixed by the mod id).
/// </summary>
public static class Log
{
    static Action<string>? s_write;

    /// <summary>Points the log at the game's; called once in Initialize.</summary>
    public static void Init(Action<string> write) => s_write = write;

    /// <summary>One line in the game's log.</summary>
    public static void Info(string message) => s_write?.Invoke(message);
}
