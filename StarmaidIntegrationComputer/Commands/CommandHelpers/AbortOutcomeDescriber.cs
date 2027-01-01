namespace StarmaidIntegrationComputer.Commands.CommandHelpers
{
    /// <summary>
    /// Builds the sentence that gets spoken after an abort. Commands that had already started can
    /// only be asked to stop, so they are counted separately - reporting them as aborted would be a
    /// lie whenever they do not honour the request.
    /// </summary>
    public static class AbortOutcomeDescriber
    {
        /// <param name="stoppedCount">Commands that had not started yet, and now never will.</param>
        /// <param name="alreadyRunningCount">Commands that were mid-execution when the abort landed.</param>
        public static string Describe(int stoppedCount, int alreadyRunningCount)
        {
            if (stoppedCount == 0 && alreadyRunningCount == 0)
            {
                return "No commands to abort.";
            }

            if (alreadyRunningCount == 0)
            {
                return $"Aborted {stoppedCount} {DescribeCommandCount(stoppedCount)}.";
            }

            if (stoppedCount == 0)
            {
                return $"Asked {alreadyRunningCount} already-running {DescribeCommandCount(alreadyRunningCount)} to stop.";
            }

            return $"Aborted {stoppedCount} {DescribeCommandCount(stoppedCount)}, and asked {alreadyRunningCount} already-running {DescribeCommandCount(alreadyRunningCount)} to stop.";
        }

        private static string DescribeCommandCount(int commandCount)
        {
            return commandCount == 1 ? "command" : "commands";
        }
    }
}
