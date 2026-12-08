using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardDefense.Core
{
    public sealed class PokerMonsterWalkCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Walk
        {
            public string key;
            public Sprite[] frames;
            public float[] times;
            public float duration;

            public Sprite Sample(float time)
            {
                float position = Mathf.Repeat(time, duration);
                for (int i = times.Length - 1; i > 0; i--)
                    if (position >= times[i]) return frames[i];
                return frames[0];
            }
        }

        [SerializeField] private Walk[] walks;
        [SerializeField] private Material spriteMaterial;
        public static Material SpriteMaterial { get; private set; }
        private static Dictionary<string, Walk> lookup;

        public static Walk Find(string key)
        {
            if (lookup == null)
            {
                lookup = new Dictionary<string, Walk>(StringComparer.Ordinal);
                var catalog = Resources.Load<PokerMonsterWalkCatalog>("Art/PokerMonsterWalkCatalog");
                if (catalog != null)
                {
                    SpriteMaterial = catalog.spriteMaterial;
                    foreach (Walk walk in catalog.walks)
                        lookup.Add(walk.key, walk);
                }
            }
            return lookup.TryGetValue(key, out Walk found) ? found : null;
        }
    }
}
