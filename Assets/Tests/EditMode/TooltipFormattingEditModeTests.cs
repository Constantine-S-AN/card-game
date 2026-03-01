using System;
using System.Collections.Generic;
using System.Reflection;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.UI;
using NUnit.Framework;
using UnityEngine;

namespace CultistTech.Tests.EditMode
{
    public sealed class TooltipFormattingEditModeTests
    {
        private static readonly BindingFlags StaticNonPublicBindingFlags =
            BindingFlags.Static | BindingFlags.NonPublic;
        private static readonly BindingFlags InstanceNonPublicBindingFlags =
            BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void Tooltip_Aspects_RenderDeterministically_SortedAndFormatted()
        {
            var formatMethod = typeof(TableRoot).GetMethod(
                "BuildTooltipAspectsSection",
                StaticNonPublicBindingFlags,
                binder: null,
                types: new[] { typeof(IReadOnlyDictionary<string, int>), typeof(Func<string, bool>) },
                modifiers: null);
            Assert.NotNull(formatMethod, "BuildTooltipAspectsSection reflection lookup failed.");

            var aspects = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["lore"] = 1,
                ["calm"] = 1,
                ["insight"] = 2,
                ["hidden"] = 3,
                ["zero"] = 0
            };

            Func<string, bool> hideAspect = aspectId => string.Equals(aspectId, "hidden", StringComparison.Ordinal);
            var text = (string)formatMethod.Invoke(null, new object[] { aspects, hideAspect });

            Assert.AreEqual(
                "Aspects\n- calm: 1\n- hidden: ???\n- insight: 2\n- lore: 1",
                text);
        }

        [Test]
        public void Tooltip_DoesNotMutateState()
        {
            var buildMethod = typeof(TableRoot).GetMethod("BuildCardInfoText", InstanceNonPublicBindingFlags);
            Assert.NotNull(buildMethod, "BuildCardInfoText reflection lookup failed.");

            var rootObject = new GameObject("TooltipStateRoot");
            try
            {
                var tableRoot = rootObject.AddComponent<TableRoot>();
                var card = new CardInstance
                {
                    instanceId = "tooltip_card",
                    defId = "note",
                    stackCount = 3,
                    remainingLifetime = 12.34f,
                    state = CardRuntimeState.Idle,
                    sourceType = "test",
                    sourceId = "tooltip"
                };
                card.overridesDelta = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["insight"] = 2,
                    ["calm"] = 1,
                    ["zero"] = 0
                };

                var definition = new CardDefinition
                {
                    id = "note",
                    label = "Note",
                    tags = new List<string> { "book" },
                    lifetimeSec = 30f
                };

                var beforeStack = card.stackCount;
                var beforeLifetime = card.remainingLifetime;
                var beforeState = card.state;
                var beforeSourceType = card.sourceType;
                var beforeSourceId = card.sourceId;
                var beforeOverrides = new Dictionary<string, int>(card.overridesDelta, StringComparer.Ordinal);

                var first = (string)buildMethod.Invoke(tableRoot, new object[] { card, definition });
                var second = (string)buildMethod.Invoke(tableRoot, new object[] { card, definition });

                Assert.AreEqual(first, second, "Tooltip rendering should be deterministic for same input.");
                Assert.AreEqual(beforeStack, card.stackCount);
                Assert.That(card.remainingLifetime, Is.EqualTo(beforeLifetime).Within(0.0001f));
                Assert.AreEqual(beforeState, card.state);
                Assert.AreEqual(beforeSourceType, card.sourceType);
                Assert.AreEqual(beforeSourceId, card.sourceId);
                CollectionAssert.AreEquivalent(beforeOverrides, card.overridesDelta);
                StringAssert.Contains("Aspects\n- calm: 1\n- insight: 2", first);
                StringAssert.Contains("Lifetime: 12.3s", first);
                StringAssert.Contains("Stack: 3", first);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rootObject);
            }
        }
    }
}
