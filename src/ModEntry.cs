using Meitou.Modding;
using Meitou.Simulation;

namespace ContainerOutlines;

/// <summary>
/// The mod's entry: registers the one settings row, the classification system (simulation side) and the frame callback that outlines containers
/// while the game's Highlight key is held.
/// </summary>
public sealed class ModEntry : IMod
{
    /// <summary>Gettext domain (<c>locale/&lt;lang&gt;/LC_MESSAGES/containeroutlines.po</c>).</summary>
    public const string TranslationDomain = "containeroutlines";

    /// <summary>Runs once per session, after the data load and before the first world.</summary>
    public void Initialize(ModContext context)
    {
        Log.Init(context.Log);

        if (!context.AddTranslations(TranslationDomain))
            Log.Info("locale: no catalogue for this language, the label stays English");

        var settings = new ContainerSettings();
        context.AddSettings(settings);

        var state = new OutlineState();
        var scan = new ContainerScanSystem(context.Data, settings, state);

        context.AddSystem("container-outlines", build => { scan.Bind(build.Data); return scan; },
            SystemAnchor.AfterPart(StandardParts.Player));
        context.AddFrame(frame => OutlineFrame.Draw(frame, state));

        Log.Info($"ready: {scan.MakerCount} maker building records, {scan.RareRecordCount} rare item records; "
                 + $"locked rare containers turn red: {(settings.LockedRareRed ? "on" : "off")}");
    }
}
