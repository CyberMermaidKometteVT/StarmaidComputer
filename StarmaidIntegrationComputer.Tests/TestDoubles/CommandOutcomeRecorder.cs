using System.Collections.Generic;
using System.Threading;

using StarmaidIntegrationComputer.Commands;

namespace StarmaidIntegrationComputer.Tests
{
    /// <summary>
    /// Subscribes to all three of a command's outcome lists at once, so a test can assert which one
    /// fired - and, just as importantly, that the other two did not. A command reporting two
    /// different outcomes is the exact bug this exists to catch.
    /// </summary>
    internal sealed class CommandOutcomeRecorder
    {
        public const string CompletedOutcome = "Completed";
        public const string AbortedOutcome = "Aborted";
        public const string FailedOutcome = "Failed";

        private readonly List<string> outcomesUseAccessorOnly = new List<string>();
        private readonly object outcomesLocker = new object();
        private readonly ManualResetEventSlim outcomeReached = new ManualResetEventSlim(false);

        public IReadOnlyList<string> Outcomes
        {
            get
            {
                lock (outcomesLocker)
                {
                    return outcomesUseAccessorOnly.ToArray();
                }
            }
        }

        public CommandOutcomeRecorder(CommandBase command)
        {
            command.OnCompleteActions.Add(completedCommand => RecordOutcome(CompletedOutcome));
            command.OnAbortActions.Add(abortedCommand => RecordOutcome(AbortedOutcome));
            command.OnFailedActions.Add(failedCommand => RecordOutcome(FailedOutcome));
        }

        /// <summary>
        /// Waits for the first outcome of any kind. Returns false if none arrived in time.
        /// </summary>
        public bool WaitForAnyOutcome(int timeoutInMilliseconds)
        {
            return outcomeReached.Wait(timeoutInMilliseconds);
        }

        private void RecordOutcome(string outcomeName)
        {
            lock (outcomesLocker)
            {
                outcomesUseAccessorOnly.Add(outcomeName);
            }

            outcomeReached.Set();
        }
    }
}
