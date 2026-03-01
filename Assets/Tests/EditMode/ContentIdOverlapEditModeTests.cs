using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Content;
using NUnit.Framework;

namespace CultistTech.Tests.EditMode
{
    public sealed class ContentIdOverlapEditModeTests
    {
        private static readonly HashSet<string> AllowedElementInfluenceIdOverlaps = new(StringComparer.Ordinal)
        {
            "mood_1",
            "rumor_1"
        };

        [Test]
        public void ElementInfluenceIdOverlaps_AreWhitelistedOnly()
        {
            var content = ContentLoader.LoadFromStreamingAssets();

            var overlaps = content.CardsById.Keys
                .Intersect(content.InfluencesById.Keys, StringComparer.Ordinal)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToList();

            CollectionAssert.IsSubsetOf(
                overlaps,
                AllowedElementInfluenceIdOverlaps,
                $"Unexpected element/influence id overlaps: {string.Join(", ", overlaps)}");
            CollectionAssert.Contains(overlaps, "mood_1");
            CollectionAssert.Contains(overlaps, "rumor_1");
        }
    }
}
