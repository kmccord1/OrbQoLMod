using System.Runtime.CompilerServices;
using Reaction;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ReactionTrigger_Helpers
    {
        private sealed class Box
        {
            public BigDouble Times;
            public int Mirror;
        }

        private static readonly ConditionalWeakTable<ReactionTrigger, Box> Times = new();

        public static void SetTimes(ReactionTrigger trigger, BigDouble times)
        {
            if (trigger == null)
            {
                return;
            }

            Box box = Times.GetValue(trigger, static _ => new Box());
            box.Times = BigDouble.Max(times, BigDouble.Zero);
            box.Mirror = box.Times.ToInt();
            trigger.times = box.Mirror;
        }

        public static bool TryGetTimes(ReactionTrigger trigger, out BigDouble times)
        {
            if (trigger != null && Times.TryGetValue(trigger, out Box box))
            {
                if (trigger.times != box.Mirror)
                {
                    box.Times = trigger.times;
                    box.Mirror = trigger.times;
                }
                times = box.Times;
                return true;
            }

            times = BigDouble.Zero;
            return false;
        }
    }
}
