using CardDefense.Cards;
using UnityEngine;
using Rules = CardDefense.Core.ProbabilityDefenseRules;

namespace CardDefense.Core
{
    public sealed partial class ProbabilityDefenseSession
    {
        private Enemy PreferredEnemy(Piece piece, System.Collections.Generic.List<Enemy> excluded)
        {
            Enemy best = null;
            float bestMatch = 0f;
            float range = Rules.Range(piece.Hand);
            foreach (Enemy enemy in enemies)
            {
                if (!enemy.Monster.IsAlive || (excluded != null && excluded.Contains(enemy))) continue;
                if ((enemy.Monster.transform.position - piece.Visual.transform.position).sqrMagnitude > range * range) continue;
                float match = Rules.Matchup(piece.Suit, enemy.Suit);
                if (match <= bestMatch) continue;
                best = enemy;
                bestMatch = match;
            }
            return best;
        }

        private Enemy NearestEnemy(Vector3 point, float radius)
        {
            Enemy best = null;
            float bestDistance = radius * radius;
            foreach (Enemy enemy in enemies)
            {
                if (!enemy.Monster.IsAlive || hits.Contains(enemy)) continue;
                float distance = (enemy.Monster.transform.position - point).sqrMagnitude;
                if (distance > bestDistance || (best != null && distance == bestDistance)) continue;
                best = enemy;
                bestDistance = distance;
            }
            return best;
        }

        private Enemy PiercingEnemy(Vector2 point, Vector2 direction)
        {
            Enemy best = null;
            float distanceLimit = 4f;
            foreach (Enemy enemy in enemies)
            {
                if (!enemy.Monster.IsAlive || hits.Contains(enemy)) continue;
                Vector2 offset = (Vector2)enemy.Monster.transform.position - point;
                float along = Vector2.Dot(offset, direction);
                float across = Mathf.Abs(offset.x * direction.y - offset.y * direction.x);
                if (along <= 0f || along > distanceLimit || across > .5f ||
                    (best != null && along == distanceLimit)) continue;
                best = enemy;
                distanceLimit = along;
            }
            return best;
        }

        private void Attack(Piece piece, Enemy primary)
        {
            Vector3 start = piece.Visual.transform.position;
            Vector3 impact = primary.Monster.transform.position;
            hits.Clear();
            PlayAttackerAnimation(piece, true, impact.x - start.x);
            effects.PlayPieceAttackSound(piece.Character?.sound, piece.Hand);
            bool authored = effects.PlayAuthoredAttack(piece.Suit, start, impact);
            Hit(piece, primary, start, piece.Hand == PokerHand.FourOfAKind && piece.Shots == 0 ? 2f : 1f, authored);
            switch (piece.Hand)
            {
                case PokerHand.Flush:
                    for (int i = 0; i < 3; i++)
                    {
                        Enemy target = NearestEnemy(impact, 1.25f);
                        if (target == null) break;
                        Hit(piece, target, impact, .45f);
                    }
                    break;
                case PokerHand.FullHouse:
                    for (int i = 0; i < 2; i++)
                    {
                        Enemy target = NearestEnemy(impact, 2f);
                        if (target == null) break;
                        Vector3 next = target.Monster.transform.position;
                        Hit(piece, target, impact, i == 0 ? .65f : .40f);
                        impact = next;
                    }
                    break;
                case PokerHand.StraightFlush when piece.Shots % 2 == 0:
                    Vector2 direction = ((Vector2)(impact - start)).normalized;
                    for (int i = 0; i < 4; i++)
                    {
                        Enemy target = PiercingEnemy(impact, direction);
                        if (target == null) break;
                        Hit(piece, target, impact, .65f);
                    }
                    break;
                case PokerHand.RoyalStraightFlush when piece.Shots == 0:
                    for (int i = 0; i < 6; i++)
                    {
                        Enemy target = PreferredEnemy(piece, hits);
                        if (target == null) break;
                        Hit(piece, target, start, .80f);
                    }
                    break;
            }
        }

        private void Hit(Piece piece, Enemy enemy, Vector3 origin, float multiplier, bool authored = false)
        {
            hits.Add(enemy);
            float damage = PieceDamage(piece) * multiplier * Rules.Matchup(piece.Suit, enemy.Suit);
            effectiveDamage[(int)piece.Suit] += Mathf.Min(damage, enemy.Monster.Health);
            Vector3 destination = enemy.Monster.transform.position;
            if (authored) effects.PlayDamageNumber(destination, damage, multiplier > 1f);
            else effects.PlayAttackFeedback(origin, destination, damage,
                multiplier > 1f, piece.Hand, piece.Suit, false);
            enemy.Monster.TakeDamage(damage);
            if (!enemy.Monster.IsAlive) CreditDefeat(enemy);
        }
    }
}
