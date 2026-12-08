using UnityEngine;

namespace CardDefense.Core
{
    public sealed partial class ProbabilityDefenseSession
    {
        private void ConfigureAttacker(Piece piece)
        {
            PokerAttackerCatalog catalog = PokerAttackerCatalog.Load();
            if (catalog == null) return;
            piece.Character = catalog.ForSuit(piece.Suit);
            Transform existing = piece.Visual.transform.Find("AttackerSprite");
            if (existing == null)
            {
                var child = new GameObject("AttackerSprite", typeof(SpriteRenderer));
                child.transform.SetParent(piece.Visual.transform, false);
                child.transform.localPosition = new Vector3(0f, -.52f, -.12f);
                child.transform.localScale = Vector3.one * 1.3f;
                piece.Actor = child.GetComponent<SpriteRenderer>();
            }
            else piece.Actor = existing.GetComponent<SpriteRenderer>();
            piece.Actor.sharedMaterial = catalog.SpriteMaterial;
            piece.Actor.sortingOrder = 4;
            piece.Actor.flipX = false;
            piece.Actor.sprite = piece.Character.move.Sample(0f);
            piece.Visual.GetComponent<SpriteRenderer>().enabled = false;
            piece.Visual.transform.Find("CardLabel").localPosition = new Vector3(-.37f, .47f, -.16f);
            piece.Visual.transform.Find("CardHandLabel").localPosition = new Vector3(0f, -.55f, -.16f);
            piece.Visual.transform.Find("CardTierLabel").gameObject.SetActive(false);
            var frame = piece.Visual.transform.Find("CardTierFrame");
            if (frame != null) frame.GetComponent<LineRenderer>().enabled = false;
        }

        private static void PlayAttackerAnimation(Piece piece, bool attack, float facing = 0f)
        {
            if (piece.Character == null)
            {
                if (attack) piece.Visual.PlayAttackPulse();
                return;
            }
            if (Mathf.Abs(facing) > .05f) piece.Actor.flipX = facing < 0f;
            piece.Animation = attack ? piece.Character.attack : piece.Character.move;
            piece.AnimationTime = 0f;
            piece.Actor.sprite = piece.Animation.Sample(0f);
        }

        private void UpdateAttackers(float dt)
        {
            foreach (Piece piece in pieces)
            {
                if (piece.Animation == null) continue;
                piece.AnimationTime += dt;
                if (!piece.Moving && (piece.Animation == piece.Character.move ||
                    piece.AnimationTime >= piece.Animation.duration))
                {
                    piece.Animation = null;
                    piece.Actor.sprite = piece.Character.move.Sample(0f);
                }
                else piece.Actor.sprite = piece.Animation.Sample(piece.AnimationTime);
            }
        }
    }
}
