using CardDefense.Cards;
using CardDefense.Core;
using UnityEngine;

namespace CardDefense.Combat
{
    public sealed partial class CombatEffectSystem
    {
        private const int AuthoredEffectsPerSuit = 8;
        private readonly AuthoredEffect[][] authoredEffects = new AuthoredEffect[4][];
        private readonly int[] nextAuthoredEffect = new int[4];

        private sealed class AuthoredEffect
        {
            public Animator animator;
            public Vector3 origin, destination;
            public float age, duration, travel;
        }

        public void ConfigureAuthoredEffects(PokerAttackerCatalog catalog)
        {
            if (catalog == null) return;
            for (int suit = 0; suit < authoredEffects.Length; suit++)
            {
                var character = catalog.ForSuit((CardSuit)suit);
                if (character.attackEffect == null || authoredEffects[suit] != null) continue;
                var prefabAnimator = character.attackEffect.GetComponent<Animator>();
                if (prefabAnimator == null || prefabAnimator.runtimeAnimatorController == null) continue;
                AnimationClip[] clips = prefabAnimator.runtimeAnimatorController.animationClips;
                if (clips.Length != 1 || clips[0].length <= 0f) continue;
                var pool = new AuthoredEffect[AuthoredEffectsPerSuit];
                for (int i = 0; i < pool.Length; i++)
                {
                    GameObject item = Instantiate(character.attackEffect, transform);
                    item.SetActive(false);
                    Animator animator = item.GetComponent<Animator>();
                    animator.applyRootMotion = false;
                    var sprite = item.GetComponent<SpriteRenderer>();
                    sprite.sharedMaterial = catalog.SpriteMaterial;
                    sprite.sortingOrder = 310;
                    pool[i] = new AuthoredEffect { animator = animator, duration = clips[0].length,
                        travel = character.effectTravelSeconds };
                }
                authoredEffects[suit] = pool;
            }
        }

        public bool PlayAuthoredAttack(CardSuit suit, Vector3 origin, Vector3 destination)
        {
            int index = (int)suit;
            var pool = authoredEffects[index];
            if (pool == null) return false;
            var effect = pool[nextAuthoredEffect[index]];
            nextAuthoredEffect[index] = (nextAuthoredEffect[index] + 1) % pool.Length;
            Vector2 direction = destination - origin;
            origin.z = destination.z = -.25f;
            effect.origin = origin;
            effect.destination = destination;
            effect.age = 0f;
            Transform visual = effect.animator.transform;
            visual.position = effect.travel > 0f ? origin : destination;
            visual.rotation = suit == CardSuit.Club || direction.sqrMagnitude < .001f
                ? Quaternion.identity : Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            effect.animator.gameObject.SetActive(true);
            effect.animator.Play(0, 0, 0f);
            effect.animator.Update(0f);
            return true;
        }

        private void UpdateAuthoredEffects()
        {
            float dt = Time.deltaTime;
            foreach (var pool in authoredEffects)
            {
                if (pool == null) continue;
                foreach (var effect in pool)
                {
                    if (!effect.animator.gameObject.activeSelf) continue;
                    effect.age += dt;
                    if (effect.age >= effect.duration)
                    {
                        effect.animator.gameObject.SetActive(false);
                        continue;
                    }
                    if (effect.travel > 0f)
                        effect.animator.transform.position = Vector3.Lerp(effect.origin,
                            effect.destination, Mathf.Clamp01(effect.age / effect.travel));
                }
            }
        }
    }
}
