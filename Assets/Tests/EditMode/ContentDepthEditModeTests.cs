using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using NUnit.Framework;

namespace CultistTech.Tests.EditMode
{
    public sealed class ContentDepthEditModeTests
    {
        [Test]
        public void ContentDepth_Legacies_AtLeast3()
        {
            var content = ContentLoader.LoadFromStreamingAssets();

            Assert.GreaterOrEqual(content.GetLegacies().Count, 3);
        }

        [Test]
        public void ContentDepth_Verbs_AtLeast6()
        {
            var content = ContentLoader.LoadFromStreamingAssets();

            Assert.GreaterOrEqual(content.VerbsById.Count, 6);
        }

        [Test]
        public void ContentDepth_Situations_AtLeast8()
        {
            var content = ContentLoader.LoadFromStreamingAssets();

            Assert.GreaterOrEqual(content.GetSituations().Count, 8);
        }

        [Test]
        public void ContentDepth_LinkedChains_AtLeast5()
        {
            var content = ContentLoader.LoadFromStreamingAssets();
            var recipesById = content.GetAllRecipes()
                .Where(item => item != null && !string.IsNullOrWhiteSpace(item.id))
                .ToDictionary(item => item.id, StringComparer.Ordinal);

            var chainCount = recipesById.Values.Count(recipe => HasChainLengthAtLeast(recipe, recipesById, 2));

            Assert.GreaterOrEqual(chainCount, 5);
        }

        private static bool HasChainLengthAtLeast(
            RecipeDefinition recipe,
            IReadOnlyDictionary<string, RecipeDefinition> recipesById,
            int minimumLength)
        {
            if (recipe == null || minimumLength <= 1)
            {
                return recipe != null;
            }

            if (recipe.linked == null || recipe.linked.Count == 0)
            {
                return false;
            }

            var visited = new HashSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrWhiteSpace(recipe.id))
            {
                visited.Add(recipe.id);
            }

            var length = 1;
            var current = recipe;
            while (current?.linked != null && current.linked.Count > 0)
            {
                var nextId = current.linked[0];
                if (string.IsNullOrWhiteSpace(nextId) || !recipesById.TryGetValue(nextId, out var next))
                {
                    break;
                }

                if (!visited.Add(nextId))
                {
                    break;
                }

                length += 1;
                if (length >= minimumLength)
                {
                    return true;
                }

                current = next;
            }

            return length >= minimumLength;
        }
    }
}
