namespace D2RLoader.Core.Switching;

/// <summary>
/// Decides which game windows should be minimised when one of them is brought
/// to the front.
///
/// This exists because the rule was only ever implemented in the Call to Front
/// panel, so the "Switch To Next Window" hotkey raised a game and left every
/// other one sitting behind it: still visible, still drawing, still holding its
/// graphics memory. The hotkey and the panel now share one answer instead of
/// two, which is the only way they cannot drift apart again.
///
/// It is deliberately pure. Everything the decision needs - whether a window is
/// ready, whether it has a window at all, whether it is already minimised,
/// whether its account is exempt - is passed in, so the rules can be tested
/// without a desktop, a game, or a running loader.
/// </summary>
public static class SwitchMinimizer
{
    /// <summary>
    /// One game window as the decision sees it. Built by the caller from the
    /// instance monitor, so this type carries no Windows handles.
    /// </summary>
    /// <param name="Pid">The game's process id. Must be non-zero.</param>
    /// <param name="Ready">True once the game has finished loading. A client
    /// still starting has no picture yet and is never touched.</param>
    /// <param name="KeepVisible">The account's "never auto-minimise" opt-out.
    /// A window carrying it is left exactly where it is.</param>
    /// <param name="Minimized">Already minimised. Minimising twice is pointless
    /// and would be counted twice in the log.</param>
    /// <param name="HasWindow">A main window was actually found. A game can be
    /// ready and still have lost its window between the poll and the key
    /// press.</param>
    public sealed record Candidate(
        int Pid,
        bool Ready,
        bool KeepVisible,
        bool Minimized,
        bool HasWindow);

    /// <summary>
    /// The pids to minimise, in the order they were given.
    ///
    /// Returns nothing at all when the "auto minimise" setting is off, which is
    /// the default: nothing in the loader minimises a window unless the user
    /// asked for it.
    /// </summary>
    /// <param name="all">Every running game the caller knows about.</param>
    /// <param name="keepPid">The game being brought to the front. Never
    /// minimised - it is the whole point of the switch.</param>
    /// <param name="skipPid">The game that held the foreground a moment ago.
    /// It is minimised last, by the caller, once it is an ordinary background
    /// window: minimising the foreground window makes Windows pick a new
    /// foreground itself, and each of those picks is a chance to land somewhere
    /// nobody asked for. Zero when no game held the foreground.</param>
    /// <param name="minimizeOthers">The "auto minimise" setting.</param>
    public static IReadOnlyList<int> Choose(
        IEnumerable<Candidate>? all,
        int keepPid,
        int skipPid,
        bool minimizeOthers)
    {
        if (!minimizeOthers) return Array.Empty<int>();
        if (all is null) return Array.Empty<int>();

        var chosen = new List<int>();

        foreach (Candidate c in all)
        {
            if (c is null) continue;
            if (c.Pid == 0) continue;
            if (c.Pid == keepPid) continue;
            if (c.Pid == skipPid) continue;
            if (!c.Ready) continue;
            if (c.KeepVisible) continue;
            if (c.Minimized) continue;
            if (!c.HasWindow) continue;

            // A pid can appear twice if the monitor saw the process under two
            // accounts while a launch settled. Minimising it twice would make
            // the log claim two windows were freed when only one was.
            if (chosen.Contains(c.Pid)) continue;

            chosen.Add(c.Pid);
        }

        return chosen;
    }

    /// <summary>
    /// Whether the game that held the foreground should be minimised at the end
    /// of the switch, as opposed to being skipped entirely.
    ///
    /// It is skipped when it is the game we are raising (nothing to do), when
    /// there was no game in front (the user was in another program, so there is
    /// nothing of ours to put away), or when its account is exempt.
    /// </summary>
    public static bool ShouldMinimiseFormerForeground(
        int formerForegroundPid,
        int keepPid,
        bool formerForegroundKeepVisible,
        bool minimizeOthers)
    {
        if (!minimizeOthers) return false;
        if (formerForegroundPid == 0) return false;
        if (formerForegroundPid == keepPid) return false;
        if (formerForegroundKeepVisible) return false;
        return true;
    }
}
