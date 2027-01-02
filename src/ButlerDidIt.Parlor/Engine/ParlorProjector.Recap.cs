using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// The page of the evening (#167), for people who weren't there as well: whoever has its link can open it. So it's as
/// strict as the TV, and leaves out what the host hasn't put on it.
/// </summary>
public static partial class ParlorProjector
{
    /// <param name="forHost">With what isn't on the page too, so the host can put it there.</param>
    public static ParlorRecapView Recap(ParlorState s, bool forHost = false)
    {
        var ranked = s.Players.OrderByDescending(p => p.Score).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return new(s.Rating,
            ranked.Select(p => new ParlorRecapPlayer(p.Name,
                // No photos of a Family party's guests, who may be children (#150).
                s.Rating == ContentRating.Family ? null : p.PhotoUrl,
                p.Score, 1 + ranked.Count(x => x.Score > p.Score), s.Notes.Count(n => n.Winners.Any(w => w.SeatId == p.SeatId)))).ToList(),
            s.Notes.Select(n => new ParlorRecapRound(n.Round, Title(n.GameId), Icon(n.GameId), n.Winners.Select(w => w.Name).ToList(), n.Moments)).ToList(),
            s.Keepsakes.Where(k => k.Shown || forHost)
                .Select(k => new KeepsakeView(k.Id, k.Round, Title(k.GameId), Icon(k.GameId), k.By, k.Title, k.Drawing, k.Text, k.Foot, k.Shown)).ToList(),
            s.Titles.Select(t => new RecapTitleView(t.Name, t.Icon, t.Title, t.Why)).ToList());
    }

    // A game we've since dropped still has its evenings.
    private static string Title(string gameId) => ParlorGames.Find(gameId)?.Title ?? ParlorGames.Title;
    private static string Icon(string gameId) => ParlorGames.Find(gameId)?.Icon ?? "🎉";
}
