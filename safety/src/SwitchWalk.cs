using System;
using System.Collections.Generic;

namespace D2RLoader.Core.Switching;

/// <summary>
/// Works out which game the "Switch To Next Window" hotkey should raise.
///
/// This is the walk that walks the running games in launch order, starting at
/// the one after whichever is in front, wrapping round at the end. It used to
/// live inline in the hotkey handler, where a game with no findable window was
/// skipped with a bare <c>continue</c> and nothing was written down. That made a
/// whole class of failure invisible: the handler logged a successful switch on
/// every press while in reality it stepped over the same accounts every time and
/// came back to the one already in front. The report that arrived was "the
/// hotkey does nothing", with a log full of lines saying it had worked.
///
/// So the walk is a pure function now. It cannot call Windows, it cannot log,
/// and it cannot be right by accident: it returns the index it chose and the
/// pids it passed over, and the caller does the raising and the explaining.
/// </summary>
public static class SwitchWalk
{
    /// <summary>
    /// One game as the walk sees it. Only two things matter: which process it
    /// is, and whether a window could actually be found for it. A game that is
    /// ready but has lost its window cannot be raised, and pretending otherwise
    /// is what made the switcher look stuck.
    /// </summary>
    public readonly record struct Game(int Pid, bool HasWindow);

    /// <summary>
    /// The outcome. <see cref="Index"/> is -1 when no game could be raised at
    /// all, which is a different answer from "raise this one" and is reported
    /// differently.
    /// </summary>
    /// <param name="Index">Position in the list handed to <see cref="Next"/>.</param>
    /// <param name="Pid">That game's process id, or 0 when none was found.</param>
    /// <param name="Skipped">Pids stepped over on the way, in the order they
    /// were passed. Empty when the very next game was usable.</param>
    public sealed record Result(int Index, int Pid, IReadOnlyList<int> Skipped);

    /// <summary>
    /// The game to raise, or a result with <see cref="Result.Index"/> of -1.
    /// </summary>
    /// <param name="currentIndex">The position of the game in front, or a
    /// negative number when the window in front is not one of ours. A negative
    /// value means "start from the beginning", which is deliberate: someone who
    /// has been in OBS wants their first account, not whichever game was in
    /// front ten minutes ago.</param>
    /// <param name="games">The running games, in the order they were started.</param>
    public static Result Next(int currentIndex, IReadOnlyList<Game>? games)
    {
        var skipped = new List<int>();

        if (games is null || games.Count == 0) return new Result(-1, 0, skipped);

        // An index that is not in the list is the same as "nothing of ours is in
        // front". It must never be read as "start at the end", because that
        // would skip the first account on a stale index.
        int start = currentIndex >= 0 && currentIndex < games.Count ? currentIndex : -1;

        for (int step = 1; step <= games.Count; step++)
        {
            int index = ((start + step) % games.Count + games.Count) % games.Count;
            Game game = games[index];

            if (game.Pid == 0 || !game.HasWindow)
            {
                skipped.Add(game.Pid);
                continue;
            }

            return new Result(index, game.Pid, skipped);
        }

        return new Result(-1, 0, skipped);
    }
}
