using System;
using CardDefense.Cards;
using UnityEngine;

namespace CardDefense.Core
{
    public sealed class PokerAttackerCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Character
        {
            public PokerMonsterWalkCatalog.Walk move;
            public PokerMonsterWalkCatalog.Walk attack;
            public AudioClip sound;
            public GameObject attackEffect;
            public float effectTravelSeconds;
        }

        [SerializeField] private Material spriteMaterial;
        [SerializeField] private Character[] characters;
        private static PokerAttackerCatalog catalog;
        public static PokerAttackerCatalog Load()
        {
            if (catalog == null) catalog = Resources.Load<PokerAttackerCatalog>("Art/PokerAttackerCatalog");
            return catalog;
        }
        public Material SpriteMaterial => spriteMaterial;
        public Character ForSuit(CardSuit suit) => characters[(int)suit];
    }
}
