using System.Collections.Generic;

using UnityEngine;

namespace ScoopBattle.Core
{
    [CreateAssetMenu(menuName = "ScoopBattle/Scoop Database", fileName = "ScoopDatabase")]
    public class ScoopDatabase : ScriptableObject
    {
        public List<ScoopData> scoops = new List<ScoopData>();

        /// <summary>Flavors purchasable up to the given tier.</summary>
        public List<ScoopData> GetPool(int maxTier)
        {
            var pool = new List<ScoopData>();
            foreach (var s in scoops)
                if (s != null && s.tier <= maxTier) pool.Add(s);
            return pool;
        }

        public List<ScoopData> GetTier(int tier)
        {
            var pool = new List<ScoopData>();
            foreach (var s in scoops)
                if (s != null && s.tier == tier) pool.Add(s);
            return pool;
        }

        public ScoopData FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var s in scoops)
                if (s != null && s.id == id) return s;
            return null;
        }
    }
}
