using Microsoft.VisualStudio.TestTools.UnitTesting;

using StarmaidIntegrationComputer.Commands.CommandHelpers;

namespace StarmaidIntegrationComputer.Tests
{
    /// <summary>
    /// The spoken abort summary. Worth pinning down because it is the only feedback the streamer
    /// gets about whether an abort actually stopped anything.
    /// </summary>
    [TestClass]
    public class AbortOutcomeDescriberTests
    {
        [TestMethod]
        public void Describe_NothingWasAborted_SaysThereWasNothingToAbort()
        {
            Assert.AreEqual("No commands to abort.", AbortOutcomeDescriber.Describe(stoppedCount: 0, alreadyRunningCount: 0));
        }

        [TestMethod]
        public void Describe_OneCommandStopped_UsesTheSingularNoun()
        {
            Assert.AreEqual("Aborted 1 command.", AbortOutcomeDescriber.Describe(stoppedCount: 1, alreadyRunningCount: 0));
        }

        [TestMethod]
        public void Describe_SeveralCommandsStopped_UsesThePluralNoun()
        {
            Assert.AreEqual("Aborted 3 commands.", AbortOutcomeDescriber.Describe(stoppedCount: 3, alreadyRunningCount: 0));
        }

        /// <summary>
        /// A command that had already started can only be asked to stop, so it must not be reported
        /// in the same breath as one that was genuinely prevented from running.
        /// </summary>
        [TestMethod]
        public void Describe_OnlyAlreadyRunningCommands_DoesNotClaimAnythingWasAborted()
        {
            string description = AbortOutcomeDescriber.Describe(stoppedCount: 0, alreadyRunningCount: 1);

            Assert.AreEqual("Asked 1 already-running command to stop.", description);
            StringAssert.Contains(description, "already-running");
        }

        [TestMethod]
        public void Describe_SeveralAlreadyRunningCommands_UsesThePluralNoun()
        {
            Assert.AreEqual("Asked 2 already-running commands to stop.", AbortOutcomeDescriber.Describe(stoppedCount: 0, alreadyRunningCount: 2));
        }

        [TestMethod]
        public void Describe_BothKinds_ReportsThemSeparately()
        {
            Assert.AreEqual("Aborted 2 commands, and asked 1 already-running command to stop.",
                AbortOutcomeDescriber.Describe(stoppedCount: 2, alreadyRunningCount: 1));
        }

        [TestMethod]
        public void Describe_BothKindsAndBothSingular_UsesTheSingularNounTwice()
        {
            Assert.AreEqual("Aborted 1 command, and asked 1 already-running command to stop.",
                AbortOutcomeDescriber.Describe(stoppedCount: 1, alreadyRunningCount: 1));
        }
    }
}
