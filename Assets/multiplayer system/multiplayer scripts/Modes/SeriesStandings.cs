using System.Collections.Generic;
using HitBoss.Multiplayer.Skate;

namespace HitBoss.Multiplayer
{
    internal static class SeriesStandings
    {
        public static int Place(IReadOnlyList<SkateCombat> players, SkateCombat player,
            bool beforeRoundAward = false, bool footballDraw = false)
        {
            var score = Score(player, beforeRoundAward, footballDraw);
            int place = 1;
            foreach (var other in players)
            {
                if (other == null || other == player || !other.IsSpawned || !other.Active) continue;
                var rival = Score(other, beforeRoundAward, footballDraw);
                if (rival.points > score.points || rival.points == score.points && rival.wins > score.wins)
                    place++;
            }
            return place;
        }

        static (int points, int wins) Score(SkateCombat player, bool beforeRoundAward, bool footballDraw)
        {
            int points = player.SeriesPoints.Value;
            int wins = player.RoundWins.Value;
            if (beforeRoundAward && player.LastRoundPoints.Value > 0)
            {
                points -= player.LastRoundPoints.Value;
                if (player.RoundPlacement.Value == 1 && !footballDraw) wins--;
            }
            return (points, wins);
        }
    }
}
