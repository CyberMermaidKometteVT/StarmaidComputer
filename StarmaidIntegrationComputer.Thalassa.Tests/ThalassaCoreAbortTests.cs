using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using StarmaidIntegrationComputer.Common.DataStructures.Audience;
using StarmaidIntegrationComputer.Common.Settings;
using StarmaidIntegrationComputer.Thalassa.Settings;

namespace StarmaidIntegrationComputer.Thalassa.Tests
{
    /// <summary>
    /// Covers how an abort reaches the rest of the application, and what happens when nothing has
    /// wired that behaviour up yet.
    /// </summary>
    [TestClass]
    public class ThalassaCoreAbortTests
    {
        private FakeVoiceToTextManager voiceToTextManager = new FakeVoiceToTextManager();
        private RecordingSpeechComputer speechComputer = new RecordingSpeechComputer();
        private FakeWakeWordProcessor wakeWordProcessor = new FakeWakeWordProcessor(new StreamerProfileSettings());

        [TestInitialize]
        public void Setup()
        {
            voiceToTextManager = new FakeVoiceToTextManager();
            speechComputer = new RecordingSpeechComputer();
            wakeWordProcessor = new FakeWakeWordProcessor(new StreamerProfileSettings());
        }

        private ThalassaCore CreateThalassaCore()
        {
            ThalassaCore thalassaCore = new ThalassaCore(
                voiceToTextManager,
                new ThalassaSettings(),
                new AudienceRegistry(),
                new FakeWakeWordProcessorFactory(wakeWordProcessor),
                new StreamerProfileSettings { AiName = "Thalassa" },
                speechComputer);

            //The real application assigns this in the main window's constructor; ThalassaCore logs
            //from every path under test, so it has to be set here too.
            thalassaCore.LoggerFactory = NullLoggerFactory.Instance;

            return thalassaCore;
        }

        /// <summary>
        /// Built the way the application builds it, before the main window assigns a logger factory.
        /// </summary>
        private ThalassaCore CreateThalassaCoreWithNoLoggerFactory()
        {
            return new ThalassaCore(
                voiceToTextManager,
                new ThalassaSettings(),
                new AudienceRegistry(),
                new FakeWakeWordProcessorFactory(wakeWordProcessor),
                new StreamerProfileSettings { AiName = "Thalassa" },
                speechComputer);
        }

        [TestMethod]
        public void AbortCommand_WhenTheBehaviourIsWiredUp_InvokesIt()
        {
            using ThalassaCore thalassaCore = CreateThalassaCore();
            int abortCallCount = 0;
            thalassaCore.AbortCommandIssued = () => abortCallCount++;

            thalassaCore.AbortCommand();

            Assert.AreEqual(1, abortCallCount);
        }

        /// <summary>
        /// The remote control path used to invoke the delegate without checking it, so an abort sent
        /// over UDP before the main window finished loading threw a NullReferenceException. Going
        /// through this method is what makes that path degrade the same way the voice path does.
        /// </summary>
        [TestMethod]
        public void AbortCommand_WhenNothingHasWiredItUp_DoesNotThrow()
        {
            using ThalassaCore thalassaCore = CreateThalassaCore();
            thalassaCore.AbortCommandIssued = null;

            thalassaCore.AbortCommand();
        }

        [TestMethod]
        public void AbortCommand_WhenNothingHasWiredItUp_DoesNotCancelListening()
        {
            using ThalassaCore thalassaCore = CreateThalassaCore();
            thalassaCore.AbortCommandIssued = null;

            thalassaCore.AbortCommand();

            Assert.AreEqual(0, voiceToTextManager.CancelCurrentListeningCallCount,
                "Aborting a command must never touch listening.");
        }

        [TestMethod]
        public void AbortCommandPhraseHeard_WithTheBehaviourWiredUp_Aborts()
        {
            using ThalassaCore thalassaCore = CreateThalassaCore();
            int abortCallCount = 0;
            thalassaCore.AbortCommandIssued = () => abortCallCount++;

            wakeWordProcessor.RaiseAbortCommandHeard();

            Assert.AreEqual(1, abortCallCount);
        }

        /// <summary>
        /// Aborting a command and telling Thalassa to stop listening are separate intents with
        /// separate phrases, so the abort phrase must leave listening alone.
        /// </summary>
        [TestMethod]
        public void AbortCommandPhraseHeard_DoesNotCancelListening()
        {
            using ThalassaCore thalassaCore = CreateThalassaCore();
            thalassaCore.AbortCommandIssued = () => { };

            wakeWordProcessor.RaiseAbortCommandHeard();

            Assert.AreEqual(0, voiceToTextManager.CancelCurrentListeningCallCount,
                "Saying the abort phrase must not stop Thalassa listening.");
        }

        [TestMethod]
        public void AbortCommandPhraseHeard_WithNothingWiredUp_DoesNotThrowAndLeavesListeningAlone()
        {
            using ThalassaCore thalassaCore = CreateThalassaCore();
            thalassaCore.AbortCommandIssued = null;

            wakeWordProcessor.RaiseAbortCommandHeard();

            Assert.AreEqual(0, voiceToTextManager.CancelCurrentListeningCallCount);
        }

        [TestMethod]
        public void AbortCommand_DoesNotSpeakAnythingItself()
        {
            using ThalassaCore thalassaCore = CreateThalassaCore();
            thalassaCore.AbortCommandIssued = () => { };

            thalassaCore.AbortCommand();

            Assert.AreEqual(0, speechComputer.SpokenText.Count,
                "Announcing the abort is the responsibility of whatever handles it, not of ThalassaCore.");
        }

        [TestMethod]
        public void CancelSpeech_PassesStraightThroughToTheSpeechComputer()
        {
            using ThalassaCore thalassaCore = CreateThalassaCore();

            thalassaCore.CancelSpeech();

            Assert.AreEqual(1, speechComputer.CancelSpeechCallCount);
        }

        /// <summary>
        /// The logger is created when the logger factory is assigned, which the main window does
        /// after construction. Anything arriving before that - an abort over UDP during startup, for
        /// instance - used to hit a null logger and throw.
        /// </summary>
        [TestMethod]
        public void AbortCommand_BeforeALoggerFactoryIsAssigned_DoesNotThrow()
        {
            using ThalassaCore thalassaCore = CreateThalassaCoreWithNoLoggerFactory();
            int abortCallCount = 0;
            thalassaCore.AbortCommandIssued = () => abortCallCount++;

            thalassaCore.AbortCommand();

            Assert.AreEqual(1, abortCallCount, "The abort still has to reach its handler without a logger.");
        }

        [TestMethod]
        public void AbortCommand_BeforeALoggerFactoryIsAssignedAndNothingWiredUp_DoesNotThrow()
        {
            using ThalassaCore thalassaCore = CreateThalassaCoreWithNoLoggerFactory();
            thalassaCore.AbortCommandIssued = null;

            thalassaCore.AbortCommand();
        }

        [TestMethod]
        public void AbortCommandPhraseHeard_BeforeALoggerFactoryIsAssigned_DoesNotThrow()
        {
            using ThalassaCore thalassaCore = CreateThalassaCoreWithNoLoggerFactory();
            int abortCallCount = 0;
            thalassaCore.AbortCommandIssued = () => abortCallCount++;

            wakeWordProcessor.RaiseAbortCommandHeard();

            Assert.AreEqual(1, abortCallCount);
        }

        [TestMethod]
        public void StartListening_BeforeALoggerFactoryIsAssigned_DoesNotThrow()
        {
            using ThalassaCore thalassaCore = CreateThalassaCoreWithNoLoggerFactory();

            thalassaCore.StartListening();

            Assert.AreEqual(1, wakeWordProcessor.StartListeningCallCount);
        }

        [TestMethod]
        public void LoggerFactory_SetToNull_LeavesThalassaCoreUsable()
        {
            using ThalassaCore thalassaCore = CreateThalassaCore();
            thalassaCore.AbortCommandIssued = () => { };

            thalassaCore.LoggerFactory = null;
            thalassaCore.AbortCommand();
        }

    }
}
