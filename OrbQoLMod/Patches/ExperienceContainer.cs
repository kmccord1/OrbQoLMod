using System;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OrbQoLMod.CostModels;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ExperienceContainer_Helpers
    {
        private sealed class Box
        {
            public BigDouble Value;
            public BigDouble Offset;
            public bool AllowBeyondInt;
        }

        private sealed class GainedBox
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<ExperienceContainer, Box> Levels = new();
        private static readonly ConditionalWeakTable<ExperienceContainer, GainedBox> LastGained = new();

        public static BigDouble Get(ExperienceContainer container)
        {
            if (container == null)
            {
                return BigDouble.Zero;
            }

            Box box = Levels.GetValue(container, static c => new Box { Value = c.currentLevel });
            return box.Value;
        }

        public static BigDouble GetDisplayLevel(IExperienceElement element)
        {
            if (element == null)
            {
                return BigDouble.Zero;
            }

            if (element is ExperienceContainer container)
            {
                return Get(container);
            }

            if (element is IHasExperienceElement hasElement)
            {
                IExperienceElement inner = hasElement.GetExperienceElement();
                if (inner != null && !ReferenceEquals(inner, element))
                {
                    return GetDisplayLevel(inner);
                }
            }

            return element.GetExperienceLevel();
        }

        public static bool AllowsBeyondInt(ExperienceContainer container)
        {
            if (container == null)
            {
                return false;
            }

            Box box = Levels.GetValue(container, static c => new Box { Value = c.currentLevel });
            return box.AllowBeyondInt;
        }

        public static void Set(ExperienceContainer container, BigDouble value, bool allowBeyondInt)
        {
            if (container == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }

            Box box = Levels.GetValue(container, static _ => new Box());
            box.Offset = BigDouble.Zero;
            box.Value = value;
            box.AllowBeyondInt |= allowBeyondInt;
            container.currentLevel = value.ToInt();
        }

        public static void SetLevel(ExperienceContainer container, BigDouble value, bool allowBeyondInt)
        {
            Set(container, value, allowBeyondInt);
            container?.CacheRequiredXp();
        }

        public static void CopyFrom(ExperienceContainer destination, ExperienceContainer source)
        {
            if (destination == null || source == null)
            {
                return;
            }

            Box sourceBox = Levels.GetValue(source, static c => new Box { Value = c.currentLevel });
            Box destinationBox = Levels.GetValue(destination, static _ => new Box());
            destinationBox.Value = sourceBox.Value;
            destinationBox.Offset = sourceBox.Offset;
            destinationBox.AllowBeyondInt = sourceBox.AllowBeyondInt;
            destination.currentLevel = destinationBox.Value.ToInt();
            destination.CacheRequiredXp();
        }

        public static BigDouble ComputeRequiredXpAt(ExperienceContainer container, BigDouble level)
        {
            BigDouble raw = container.listMode
                ? container.requiredXpPerLevelList
                    .MultiplyScalarModOnly(container.perLevelScaling)
                    .MultiplyScalar(level)
                    .Adjust(container.requiredXpBase)
                : container.requiredXpPerLevel
                    .MultiplyScalar(container.perLevelScaling)
                    .MultiplyScalar(level)
                    .Adjust(container.requiredXpBase);
            return container.modifyReqFunc?.Invoke(raw) ?? raw;
        }

        public static BigDouble ComputeRequiredXp(ExperienceContainer container)
        {
            return ComputeRequiredXpAt(container, Get(container));
        }

        private static string Describe(ExperienceContainer container)
        {
            string referenceName = null;
            string referenceType = null;
            try
            {
                referenceName = container.reference?.GetName();
                referenceType = container.reference?.GetType().Name;
            }
            catch
            {
                // Tooltip references are optional; fall back to the generic label.
            }

            if (referenceName == null)
            {
                return $"ExperienceContainer(listMode={container.listMode})";
            }

            return referenceType == null
                ? $"ExperienceContainer({referenceName}, listMode={container.listMode})"
                : $"ExperienceContainer({referenceType}:{referenceName}, listMode={container.listMode})";
        }

        public static void WriteSaveLevel(JsonSaveData result, string key, BigDouble level)
        {
            if (result?.obj == null)
            {
                return;
            }

            if (BigDouble.IsNaN(level))
            {
                level = BigDouble.Zero;
            }

            result.obj[key] = level.ToString();
            result.data = result.obj.ToString(Formatting.None);
        }

        public static bool TryReadSaveLevel(JObject data, string key, out BigDouble level)
        {
            level = BigDouble.Zero;
            if (data == null)
            {
                return false;
            }

            JToken token = data[key];
            if (token == null || token.Type == JTokenType.Null)
            {
                return false;
            }

            try
            {
                level = BigDouble.Parse(token.ToString());
            }
            catch
            {
                return false;
            }

            data[key] = level.ToInt();
            return true;
        }

        private static void SetLastGained(ExperienceContainer container, BigDouble value)
        {
            if (container == null)
            {
                return;
            }

            GainedBox box = LastGained.GetValue(container, static _ => new GainedBox());
            box.Value = value;
        }

        public static BigDouble TakeLastGained(ExperienceContainer container)
        {
            if (container == null)
            {
                return BigDouble.Zero;
            }

            if (LastGained.TryGetValue(container, out GainedBox box))
            {
                BigDouble value = box.Value;
                box.Value = BigDouble.Zero;
                return value;
            }

            return BigDouble.Zero;
        }

        private static BigDouble ConsumeExperience(BigDouble experience, BigDouble cost)
        {
            BigDouble remainder = BigDoubleMath.SubtractOrKeep(experience, cost);
            if (remainder == experience && cost > 0
                && !BigDoubleMath.IsNegligible(cost, experience))
            {
                // The spend is at the precision limit of the stored XP; leaving it
                // in place would allow the same XP to be spent again forever.
                return BigDouble.Zero;
            }

            return remainder;
        }

        private static void AddLevelOffset(ExperienceContainer container, BigDouble amount)
        {
            if (container == null || !(amount > 0))
            {
                return;
            }

            Box box = Levels.GetValue(container, static c => new Box { Value = c.currentLevel });
            box.Offset += amount;
        }

        public static BigDouble GainBigLevels(ExperienceContainer container)
        {
            if (container == null)
            {
                return BigDouble.Zero;
            }

            ScalingModel model = ScalingModel.TryCreateForContainer(container, Describe(container));
            if (model == null)
            {
                return BigDouble.Zero;
            }

            BigDouble experience = container.experience;
            BigDouble currentLevel = Get(container);
            if (BigDouble.IsNaN(experience) || BigDouble.IsNaN(currentLevel))
            {
                ModLogger.Warn(
                    $"[ScalingModel] NaN state for {Describe(container)} level={currentLevel} xp={experience}; skipping gain");
                return BigDouble.Zero;
            }

            ScalingModel.BucketResult result;
            try
            {
                result = model.FindAffordable(currentLevel, experience);

            }
            catch (System.Exception ex)
            {
                ModLogger.Warn(
                    $"[ScalingModel] Gain calculation failed for {Describe(container)} " +
                    $"level={currentLevel} xp={experience} scaling={container.perLevelScaling} " +
                    $"model={model.Name}: {ex}");
                return BigDouble.Zero;
            }

            if (result.Count <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble newLevel = currentLevel + result.Count;
            if (newLevel == currentLevel)
            {
                if (!(result.Cost > 0))
                {
                    return BigDouble.Zero;
                }

                // At layer 2+ a +1 level gain is below BigDouble precision. Consume the
                // affordable XP and remember the unrepresentable increments in memory so
                // the level bar resets and LevelMastery/ApplyLevelMastery still fire.
                AddLevelOffset(container, result.Count);
                container.experience = ConsumeExperience(experience, result.Cost);
                container.CacheReadyToLevel();
                SetLastGained(container, result.Count);
                return BigDouble.One;
            }

            container.experience = ConsumeExperience(experience, result.Cost);
            SetLevel(container, newLevel, true);
            container.CacheReadyToLevel();
            SetLastGained(container, result.Count);
            return result.Count;
        }

        public static int CalculateGainedLevels(ExperienceContainer container, bool allowBeyondInt)
        {
            if (container == null)
            {
                return 0;
            }

            ScalingModel model = ScalingModel.TryCreateForContainer(container, Describe(container));
            if (model == null)
            {
                return 0;
            }

            BigDouble experience = container.experience;
            BigDouble currentLevel = Get(container);

            ScalingModel.BucketResult result = model.FindAffordable(currentLevel, experience);
            if (result.Count <= 0)
            {
                return 0;
            }

            BigDouble newLevel = currentLevel + result.Count;
            if (newLevel == currentLevel)
            {
                if (!(result.Cost > 0))
                {
                    return 0;
                }

                // See GainBigLevels: consume the spend and keep the unrepresentable
                // increments in memory so the bar resets instead of staying full.
                AddLevelOffset(container, result.Count);
                container.experience = ConsumeExperience(experience, result.Cost);
                container.CacheReadyToLevel();
                SetLastGained(container, result.Count);
                return 1;
            }

            container.experience = ConsumeExperience(experience, result.Cost);
            SetLevel(container, newLevel, true);
            container.CacheReadyToLevel();
            SetLastGained(container, result.Count);
            return result.Count.ToInt();
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), nameof(ExperienceContainer.SetLevel))]
    public static class ExperienceContainer_SetLevel
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, int level)
        {
            ExperienceContainer_Helpers.SetLevel(__instance, level, false);
            return false;
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), nameof(ExperienceContainer.GainOneLevel))]
    public static class ExperienceContainer_GainOneLevel
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, ref int __result)
        {
            BigDouble required = ExperienceContainer_Helpers.ComputeRequiredXp(__instance);
            if ((BigDouble)__instance.experience >= required)
            {
                __instance.experience = BigDoubleMath.SubtractOrKeep(__instance.experience, required);
                ExperienceContainer_Helpers.SetLevel(
                    __instance, ExperienceContainer_Helpers.Get(__instance) + BigDouble.One, false);
                __result = 1;
            }
            else
            {
                __result = 0;
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), "ComputeRequiredXp")]
    public static class ExperienceContainer_ComputeRequiredXp
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, ref global::BigDouble __result)
        {
            __result = ExperienceContainer_Helpers.ComputeRequiredXp(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), nameof(ExperienceContainer.GetRequiredExperience))]
    public static class ExperienceContainer_GetRequiredExperience
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, ref global::BigDouble __result)
        {
            try
            {
                __result = BigDoubleBridge.ToOld(
                    ExperienceContainer_Helpers.ComputeRequiredXp(__instance));
                return false;
            }
            catch
            {
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), nameof(ExperienceContainer.GetGainedLevelsList))]
    public static class ExperienceContainer_GetGainedLevelsList
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, ref int __result)
        {
            __result = ExperienceContainer_Helpers.GainBigLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), "GetGainedLevelsSingle")]
    public static class ExperienceContainer_GetGainedLevelsSingle
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, ref int __result)
        {
            __result = ExperienceContainer_Helpers.GainBigLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), MethodType.Constructor, new[] { typeof(ExperienceContainer) })]
    public static class ExperienceContainer_CopyConstructor
    {
        [HarmonyPostfix]
        public static void Postfix(ExperienceContainer __instance, ExperienceContainer __0)
        {
            ExperienceContainer_Helpers.CopyFrom(__instance, __0);
        }
    }
}
