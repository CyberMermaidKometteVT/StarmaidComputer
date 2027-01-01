using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using StarmaidIntegrationComputer.Commands.Enums;

namespace StarmaidIntegrationComputer.Tests
{
    /// <summary>
    /// Covers the command lifecycle, which is what abort rides on. The rule being protected
    /// throughout is that exactly one outcome list ever fires for a given command.
    /// </summary>
    [TestClass]
    public class CommandBaseTests
    {
        /// <summary>
        /// Short enough that tests do not wait on it, long enough to survive a loaded build agent.
        /// </summary>
        private const int ShortDelayInMilliseconds = 25;

        private const int TestTimeoutInMilliseconds = 5000;

        /// <summary>
        /// The default execution delay. Tests that want to abort before execution leave it alone, so
        /// there is no race against the timer.
        /// </summary>
        private const int DefaultDelayInMilliseconds = 10 * 1000;

        private RecordingSpeechComputer speechComputer = new RecordingSpeechComputer();

        [TestInitialize]
        public void Setup()
        {
            speechComputer = new RecordingSpeechComputer();
        }

        [TestMethod]
        public void Execute_CommandSucceeds_FiresOnlyCompleteActions()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.DelayInMilliseconds = ShortDelayInMilliseconds;

            command.Execute();

            Assert.IsTrue(recorder.WaitForAnyOutcome(TestTimeoutInMilliseconds), "The command never reached an outcome.");
            AssertOutcomesAre(recorder, CommandOutcomeRecorder.CompletedOutcome);
            Assert.AreEqual(CommandLifecycleState.Completed, command.State);
            Assert.AreEqual(1, command.PerformCommandCallCount);
        }

        [TestMethod]
        public void Execute_CommandThrows_FiresOnlyFailedActions()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => throw new InvalidOperationException("the command exploded"));
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.DelayInMilliseconds = ShortDelayInMilliseconds;

            command.Execute();

            Assert.IsTrue(recorder.WaitForAnyOutcome(TestTimeoutInMilliseconds), "The command never reached an outcome.");
            AssertOutcomesAre(recorder, CommandOutcomeRecorder.FailedOutcome);
            Assert.AreEqual(CommandLifecycleState.Failed, command.State);
        }

        /// <summary>
        /// A thrown command used to fire no outcome at all, which left it in the executing list
        /// forever and permanently inflated the abort button.
        /// </summary>
        [TestMethod]
        public void Execute_CommandThrows_StillReachesATerminalStateAndSaysSo()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => throw new InvalidOperationException("the command exploded"));
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.DelayInMilliseconds = ShortDelayInMilliseconds;

            command.Execute();

            Assert.IsTrue(recorder.WaitForAnyOutcome(TestTimeoutInMilliseconds), "A command that throws has to reach a terminal state, or it is stuck forever.");
            Assert.AreEqual(1, speechComputer.SpokenText.Count, "The failure should have been announced exactly once.");
            StringAssert.Contains(speechComputer.SpokenText[0], "the command exploded");
        }

        /// <summary>
        /// Validation failing is routine - the Twitch chatbot not being connected yet, for instance -
        /// and used to strand the command in the executing list just like a thrown exception did.
        /// </summary>
        [TestMethod]
        public void Execute_ValidationFails_FiresOnlyFailedActionsAndNeverRunsTheCommand()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.ValidationResult = false;
            command.DelayInMilliseconds = ShortDelayInMilliseconds;

            command.Execute();

            AssertOutcomesAre(recorder, CommandOutcomeRecorder.FailedOutcome);
            Assert.AreEqual(CommandLifecycleState.Failed, command.State);
            Assert.AreEqual(0, command.PerformCommandCallCount);
        }

        [TestMethod]
        public void Execute_ValidationFails_DoesNotSpeakOnTopOfValidationsOwnExplanation()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);
            command.ValidationResult = false;

            command.Execute();

            Assert.AreEqual(0, speechComputer.SpokenText.Count, "Validation speaks for itself; the lifecycle must not add a second message.");
        }

        [TestMethod]
        public void Abort_BeforeTheDelayElapses_StopsTheCommandOutrightAndFiresOnlyAbortActions()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.Execute();

            CommandAbortResult abortResult = command.Abort();

            Assert.AreEqual(CommandAbortResult.AbortedBeforeExecution, abortResult);
            AssertOutcomesAre(recorder, CommandOutcomeRecorder.AbortedOutcome);
            Assert.AreEqual(CommandLifecycleState.Aborted, command.State);
            Assert.AreEqual(0, command.PerformCommandCallCount);
        }

        [TestMethod]
        public void Abort_BeforeExecuteIsEvenCalled_PreventsTheCommandFromStarting()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.DelayInMilliseconds = ShortDelayInMilliseconds;

            CommandAbortResult abortResult = command.Abort();
            command.Execute();

            Assert.AreEqual(CommandAbortResult.AbortedBeforeExecution, abortResult);
            Assert.AreEqual(CommandLifecycleState.Aborted, command.State);
            Assert.AreEqual(0, command.PerformCommandCallCount);
            AssertOutcomesAre(recorder, CommandOutcomeRecorder.AbortedOutcome);
        }

        /// <summary>
        /// The headline bug: aborting a command that had already started used to report it as aborted
        /// immediately and then report it as completed as well, while the work carried on regardless.
        /// </summary>
        [TestMethod]
        public void Abort_WhileExecutingAndTheCommandIgnoresItsToken_ReportsNothingUntilTheCommandActuallyFinishes()
        {
            using ManualResetEventSlim releaseCommandBody = new ManualResetEventSlim(false);
            TestCommand command = new TestCommand(speechComputer, abortToken =>
            {
                releaseCommandBody.Wait(TestTimeoutInMilliseconds);

                return Task.CompletedTask;
            });
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.DelayInMilliseconds = ShortDelayInMilliseconds;

            command.Execute();
            Assert.IsTrue(command.PerformCommandStarted.Wait(TestTimeoutInMilliseconds), "The command body never started.");

            CommandAbortResult abortResult = command.Abort();

            Assert.AreEqual(CommandAbortResult.CancellationRequestedWhileExecuting, abortResult);
            Assert.AreEqual(0, recorder.Outcomes.Count, "Aborting a running command must not report an outcome while the command is still running.");

            releaseCommandBody.Set();

            Assert.IsTrue(recorder.WaitForAnyOutcome(TestTimeoutInMilliseconds), "The command never reached an outcome.");
            AssertOutcomesAre(recorder, CommandOutcomeRecorder.CompletedOutcome);
            Assert.AreEqual(CommandLifecycleState.Completed, command.State);
        }

        [TestMethod]
        public void Abort_WhileExecutingAndTheCommandHonoursItsToken_FiresOnlyAbortActions()
        {
            using ManualResetEventSlim releaseCommandBody = new ManualResetEventSlim(false);
            TestCommand command = new TestCommand(speechComputer, abortToken =>
            {
                releaseCommandBody.Wait(TestTimeoutInMilliseconds);
                abortToken.ThrowIfCancellationRequested();

                return Task.CompletedTask;
            });
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.DelayInMilliseconds = ShortDelayInMilliseconds;

            command.Execute();
            Assert.IsTrue(command.PerformCommandStarted.Wait(TestTimeoutInMilliseconds), "The command body never started.");

            command.Abort();
            releaseCommandBody.Set();

            Assert.IsTrue(recorder.WaitForAnyOutcome(TestTimeoutInMilliseconds), "The command never reached an outcome.");
            AssertOutcomesAre(recorder, CommandOutcomeRecorder.AbortedOutcome);
            Assert.AreEqual(CommandLifecycleState.Aborted, command.State);
        }

        [TestMethod]
        public void Abort_WhileExecutingAndTheCommandHonoursItsToken_DoesNotAnnounceACommandFailure()
        {
            using ManualResetEventSlim releaseCommandBody = new ManualResetEventSlim(false);
            TestCommand command = new TestCommand(speechComputer, abortToken =>
            {
                releaseCommandBody.Wait(TestTimeoutInMilliseconds);
                abortToken.ThrowIfCancellationRequested();

                return Task.CompletedTask;
            });
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.DelayInMilliseconds = ShortDelayInMilliseconds;

            command.Execute();
            Assert.IsTrue(command.PerformCommandStarted.Wait(TestTimeoutInMilliseconds), "The command body never started.");

            command.Abort();
            releaseCommandBody.Set();

            Assert.IsTrue(recorder.WaitForAnyOutcome(TestTimeoutInMilliseconds), "The command never reached an outcome.");
            Assert.AreEqual(0, speechComputer.SpokenText.Count, "An honoured abort is not a failure, so nothing should be announced as one.");
        }

        [TestMethod]
        public void Abort_CalledTwiceBeforeExecution_FiresAbortActionsOnceAndThenReportsAlreadyFinished()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.Execute();

            CommandAbortResult firstAbortResult = command.Abort();
            CommandAbortResult secondAbortResult = command.Abort();

            Assert.AreEqual(CommandAbortResult.AbortedBeforeExecution, firstAbortResult);
            Assert.AreEqual(CommandAbortResult.AlreadyFinished, secondAbortResult);
            AssertOutcomesAre(recorder, CommandOutcomeRecorder.AbortedOutcome);
        }

        [TestMethod]
        public void Abort_AfterTheCommandCompleted_ReportsAlreadyFinishedAndAddsNoOutcome()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.DelayInMilliseconds = ShortDelayInMilliseconds;

            command.Execute();
            Assert.IsTrue(recorder.WaitForAnyOutcome(TestTimeoutInMilliseconds), "The command never reached an outcome.");

            CommandAbortResult abortResult = command.Abort();

            Assert.AreEqual(CommandAbortResult.AlreadyFinished, abortResult);
            AssertOutcomesAre(recorder, CommandOutcomeRecorder.CompletedOutcome);
            Assert.AreEqual(CommandLifecycleState.Completed, command.State);
        }

        [TestMethod]
        public void Execute_CalledTwice_RunsTheCommandOnce()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            command.DelayInMilliseconds = ShortDelayInMilliseconds;

            command.Execute();
            command.Execute();

            Assert.IsTrue(recorder.WaitForAnyOutcome(TestTimeoutInMilliseconds), "The command never reached an outcome.");
            Assert.AreEqual(1, command.PerformCommandCallCount);
            AssertOutcomesAre(recorder, CommandOutcomeRecorder.CompletedOutcome);
        }

        [TestMethod]
        public void State_BeforeAnythingHappens_IsNotStarted()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);

            Assert.AreEqual(CommandLifecycleState.NotStarted, command.State);
            Assert.IsFalse(command.IsRunning);
            Assert.IsFalse(command.IsCompleted);
        }

        [TestMethod]
        public void State_DuringTheExecutionDelay_IsWaitingToExecute()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);

            command.Execute();

            Assert.AreEqual(CommandLifecycleState.WaitingToExecute, command.State);
            Assert.IsTrue(command.IsRunning);
            Assert.IsFalse(command.IsCompleted);
        }

        /// <summary>
        /// The setter used to be ignored, because the interval was only read once in the constructor.
        /// Before that fix this test would sit through the full ten second default and time out.
        /// </summary>
        [TestMethod]
        public void DelayInMilliseconds_SetAfterConstruction_ActuallyShortensTheExecutionDelay()
        {
            TestCommand command = new TestCommand(speechComputer, abortToken => Task.CompletedTask);
            CommandOutcomeRecorder recorder = new CommandOutcomeRecorder(command);
            Stopwatch executionStopwatch = Stopwatch.StartNew();

            command.DelayInMilliseconds = ShortDelayInMilliseconds;
            command.Execute();

            Assert.IsTrue(recorder.WaitForAnyOutcome(TestTimeoutInMilliseconds), "The command never reached an outcome.");
            executionStopwatch.Stop();

            Assert.AreEqual(ShortDelayInMilliseconds, command.DelayInMilliseconds);
            Assert.IsTrue(executionStopwatch.ElapsedMilliseconds < DefaultDelayInMilliseconds,
                $"The command took {executionStopwatch.ElapsedMilliseconds}ms, which suggests it used the default delay instead of the one that was set.");
        }

        private static void AssertOutcomesAre(CommandOutcomeRecorder recorder, params string[] expectedOutcomes)
        {
            CollectionAssert.AreEqual(expectedOutcomes, recorder.Outcomes.ToArray(),
                $"Expected outcomes [{string.Join(", ", expectedOutcomes)}] but got [{string.Join(", ", recorder.Outcomes)}].");
        }
    }
}
