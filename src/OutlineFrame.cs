using System.Numerics;
using System.Reflection;
using Meitou.Modding;

namespace ContainerOutlines;

/// <summary>
/// The host-thread half: while the game's Highlight key is held, outlines the classified containers within the same range the original uses for
/// its character outlines (the Highlight range setting, around the camera target), nearest first, at most 512 a frame (the outline API's cap).
/// </summary>
public static class OutlineFrame
{
    /// <summary>The outline API's cap of objects per frame.</summary>
    const int MaxOutlines = 512;

    /// <summary>The default Highlight range (PlayerSeat.DefaultHighlightReach), used when the setting cannot be read.</summary>
    const float FallbackReach = 1000f;

    static readonly FieldInfo? HostField = typeof(ModFrame).GetField("_host", BindingFlags.Instance | BindingFlags.NonPublic);
    static MemberInfo? s_configMember;
    static MemberInfo? s_reachMember;
    static MemberInfo? s_hoverOutlineMember;

    static readonly List<(float Distance, int Index)> s_candidates = [];
    static bool s_loggedHighlight, s_loggedCandidates, s_loggedFirstCall;

    /// <summary>Outlines the containers for this frame when the Highlight key is held.</summary>
    public static void Draw(ModFrame frame, OutlineState state)
    {
        if (frame.ModalOpen) return;

        bool highlighting = frame.Highlight || frame.Alt;
        if (!highlighting) return;

        var entries = state.Entries;
        if (!s_loggedHighlight)
        {
            s_loggedHighlight = true;
            Log.Info($"highlight seen: highlightKey={frame.Highlight} alt={frame.Alt} entries={entries.Length} snapshotContainers={frame.Snapshot.Containers.Count}");
        }

        if (entries.Length == 0) return;

        float reach = Reach(frame, out bool hoverOutline);
        if (!hoverOutline) return;

        Vector3 centre = frame.CameraTarget;
        float reachSquared = reach * reach;

        s_candidates.Clear();
        for (int index = 0; index < entries.Length; index++)
        {
            float distance = Vector3.DistanceSquared(entries[index].Position, centre);
            if (distance <= reachSquared)
                s_candidates.Add((distance, index));
        }

        if (!s_loggedCandidates)
        {
            s_loggedCandidates = true;
            Log.Info($"highlight candidates: reach={reach:0} centre={centre} inReach={s_candidates.Count} of {entries.Length}"
                     + (s_candidates.Count > 0 ? $" first={entries[s_candidates[0].Index].Id} at {s_candidates[0].Distance:0}" : ""));
        }

        if (s_candidates.Count == 0) return;
        s_candidates.Sort(static (left, right) => left.Distance.CompareTo(right.Distance));

        int count = Math.Min(s_candidates.Count, MaxOutlines);
        for (int i = 0; i < count; i++)
        {
            var entry = entries[s_candidates[i].Index];
            bool accepted = frame.Outline(entry.Id, entry.Colour);
            if (!s_loggedFirstCall)
            {
                s_loggedFirstCall = true;
                Log.Info($"first Outline call: id={entry.Id} accepted={accepted}");
            }
        }
    }

    /// <summary>
    /// Reads the player's Highlight range and the Hover outline switch from the host the frame belongs to (not on the mod API); falls back to the
    /// defaults when the members moved.
    /// </summary>
    static float Reach(ModFrame frame, out bool hoverOutline)
    {
        hoverOutline = true;
        try
        {
            if (HostField?.GetValue(frame) is { } host)
            {
                var hostType = host.GetType();
                s_configMember ??= (MemberInfo?)hostType.GetProperty("Config", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                                   ?? hostType.GetField("Config", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (Read(host, s_configMember) is { } config)
                {
                    var configType = config.GetType();
                    s_reachMember ??= (MemberInfo?)configType.GetProperty("HighlightReach", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                                      ?? configType.GetField("HighlightReach", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    s_hoverOutlineMember ??= (MemberInfo?)configType.GetProperty("HoverOutline", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                                             ?? configType.GetField("HoverOutline", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

                    if (Read(config, s_hoverOutlineMember) is bool hover) hoverOutline = hover;
                    if (Read(config, s_reachMember) is float reach && reach > 0f) return reach;
                }
            }
        }
        catch
        {
            // Reflection is best-effort: the outline still shows with the default range.
        }

        return FallbackReach;
    }

    static object? Read(object target, MemberInfo? member) => member switch
    {
        PropertyInfo property => property.GetValue(target),
        FieldInfo field => field.GetValue(target),
        _ => null,
    };
}
