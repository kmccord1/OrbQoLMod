namespace OrbQoLMod.Helpers
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class PlotActionMath
    {
        public static int GetRotatingCompletions(
            BigDouble timeLeft,
            BigDouble maxTime,
            BigDouble elapsed,
            BigDouble limit,
            out BigDouble remainingTime)
        {
            remainingTime = BigDouble.Max(timeLeft, BigDouble.Zero);
            if (BigDouble.IsNaN(timeLeft) || BigDouble.IsNaN(maxTime)
                || BigDouble.IsNaN(elapsed) || BigDouble.IsNaN(limit))
            {
                return 0;
            }

            limit = BigDouble.Max(limit, BigDouble.Zero);
            if (!(elapsed > 0) || !(limit > 0))
            {
                return 0;
            }

            if (elapsed <= timeLeft)
            {
                remainingTime = timeLeft - elapsed;
                return 0;
            }

            BigDouble overshoot = elapsed - timeLeft;
            int completions;
            if (!(maxTime > 0))
            {
                completions = ClampCount(limit);
                remainingTime = BigDouble.Zero;
                return completions;
            }

            BigDouble periods = (overshoot / maxTime).ceil();
            BigDouble completed = periods;
            if (completed > limit)
            {
                completed = limit;
            }

            completions = ClampCount(completed);
            remainingTime = BigDouble.Max(periods * maxTime - overshoot, BigDouble.Zero);
            return completions;
        }

        public static int GetFullTimerCompletions(
            BigDouble maxTime,
            BigDouble elapsed,
            BigDouble limit,
            out BigDouble remainingTime)
        {
            remainingTime = BigDouble.Max(maxTime, BigDouble.Zero);
            if (BigDouble.IsNaN(maxTime) || BigDouble.IsNaN(elapsed) || BigDouble.IsNaN(limit))
            {
                return 0;
            }

            limit = BigDouble.Max(limit, BigDouble.Zero);
            if (!(elapsed > 0) || !(limit > 0))
            {
                return 0;
            }

            if (!(maxTime > 0))
            {
                remainingTime = BigDouble.Zero;
                return ClampCount(limit);
            }

            BigDouble periods = (elapsed / maxTime).ceil();
            BigDouble completed = periods - BigDouble.One;
            if (completed < 0)
            {
                completed = BigDouble.Zero;
            }
            if (completed > limit)
            {
                completed = limit;
            }

            remainingTime = BigDouble.Max(periods * maxTime - elapsed, BigDouble.Zero);
            return ClampCount(completed);
        }

        private static int ClampCount(BigDouble value)
        {
            if (!(value > 0) || BigDouble.IsNaN(value))
            {
                return 0;
            }
            return value >= int.MaxValue ? int.MaxValue : value.ToInt();
        }
    }
}
