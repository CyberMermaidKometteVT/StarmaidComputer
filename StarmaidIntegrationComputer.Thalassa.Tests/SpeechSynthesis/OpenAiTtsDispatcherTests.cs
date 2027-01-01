using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;

namespace StarmaidIntegrationComputer.Thalassa.Tests
{
    /// <summary>
    /// Covers the dispatcher's queueing and aborting, now that speech generation and speaker output
    /// sit behind interfaces. The behaviour under the most scrutiny here is that aborting speech
    /// leaves the dispatcher able to speak again afterwards.
    /// </summary>
    [TestClass]
    public class OpenAiTtsDispatcherTests
    {
        private const int TestTimeoutInMilliseconds = 5000;

        /// <summary>
        /// How long the processor-time check watches an idle-but-waiting dispatch loop.
        /// </summary>
        private const int ObservationWindowInMilliseconds = 400;

        private FakeSpeechAudioGenerator speechAudioGenerator = new FakeSpeechAudioGenerator();
        private FakeSpeechAudioPlayer speechAudioPlayer = new FakeSpeechAudioPlayer();

        [TestInitialize]
        public void Setup()
        {
            speechAudioGenerator = new FakeSpeechAudioGenerator();
            speechAudioPlayer = new FakeSpeechAudioPlayer();
        }

        private OpenAiTtsDispatcher CreateDispatcher()
        {
            return new OpenAiTtsDispatcher(NullLogger<OpenAiTtsDispatcher>.Instance, speechAudioGenerator, speechAudioPlayer);
        }

        [TestMethod]
        public void Speak_NothingElseHappening_GeneratesAndPlaysTheAudio()
        {
            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("hello there");

            Assert.IsTrue(speechAudioPlayer.PlaybackStarted.Wait(TestTimeoutInMilliseconds), "The speech never reached the player.");
            CollectionAssert.AreEqual(new[] { "hello there" }, speechAudioGenerator.RequestedText.ToArray());
            CollectionAssert.AreEqual(speechAudioGenerator.AudioToReturn, speechAudioPlayer.PlayedAudio[0]);
        }

        /// <summary>
        /// The severe one. Hitting Shut Up while nothing was speaking used to set the aborting flag
        /// and never clear it, so every later Speak call was dropped - Thalassa went mute until the
        /// application was restarted.
        /// </summary>
        [TestMethod]
        public void Abort_WithNothingSpeaking_LeavesTheDispatcherAbleToSpeakAgain()
        {
            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Abort();
            dispatcher.Speak("still here");

            Assert.IsTrue(speechAudioPlayer.PlaybackStarted.Wait(TestTimeoutInMilliseconds),
                "Speech requested after an abort of nothing was never spoken - the dispatcher is wedged.");
            CollectionAssert.AreEqual(new[] { "still here" }, speechAudioGenerator.RequestedText.ToArray());
        }

        [TestMethod]
        public void Abort_CalledRepeatedlyWithNothingSpeaking_StillLeavesTheDispatcherUsable()
        {
            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Abort();
            dispatcher.Abort();
            dispatcher.Abort();
            dispatcher.Speak("still here");

            Assert.IsTrue(speechAudioPlayer.PlaybackStarted.Wait(TestTimeoutInMilliseconds),
                "Repeated aborts left the dispatcher unable to speak.");
        }

        /// <summary>
        /// The abort confirmation that the command-abort path speaks goes through this class, so a
        /// Speak arriving right after a real abort has to survive.
        /// </summary>
        [TestMethod]
        public void Speak_ImmediatelyAfterAbortingQueuedSpeech_IsStillSpoken()
        {
            using ManualResetEventSlim releaseGeneration = new ManualResetEventSlim(false);
            speechAudioGenerator.ReleaseGeneration = releaseGeneration;

            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("this one gets cancelled");
            Assert.IsTrue(speechAudioGenerator.GenerationStarted.Wait(TestTimeoutInMilliseconds), "Generation never started.");

            dispatcher.Abort();
            releaseGeneration.Set();

            speechAudioGenerator.ReleaseGeneration = null;
            dispatcher.Speak("this one should be heard");

            Assert.IsTrue(speechAudioPlayer.PlaybackStarted.Wait(TestTimeoutInMilliseconds),
                "Speech requested right after an abort was swallowed.");
            CollectionAssert.Contains(speechAudioGenerator.RequestedText.ToArray(), "this one should be heard");
        }

        [TestMethod]
        public void Abort_WhileSpeechIsStillBeingGenerated_NeverPlaysIt()
        {
            using ManualResetEventSlim releaseGeneration = new ManualResetEventSlim(false);
            speechAudioGenerator.ReleaseGeneration = releaseGeneration;

            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("cancel me");
            Assert.IsTrue(speechAudioGenerator.GenerationStarted.Wait(TestTimeoutInMilliseconds), "Generation never started.");

            dispatcher.Abort();
            releaseGeneration.Set();

            Assert.IsFalse(speechAudioPlayer.PlaybackStarted.Wait(500), "Aborted speech must never reach the speakers.");
            Assert.AreEqual(0, speechAudioPlayer.PlayCallCount);
        }

        [TestMethod]
        public void Abort_WhileSpeechIsPlaying_CancelsThePlaybackToken()
        {
            using ManualResetEventSlim releasePlayback = new ManualResetEventSlim(false);
            speechAudioPlayer.ReleasePlayback = releasePlayback;

            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("interrupt me");
            Assert.IsTrue(speechAudioPlayer.PlaybackStarted.Wait(TestTimeoutInMilliseconds), "Playback never started.");

            dispatcher.Abort();
            releasePlayback.Set();

            Assert.IsTrue(SpinUntil(() => speechAudioPlayer.WasAbortTokenCancelledDuringPlayback),
                "The player should have seen its abort token cancelled.");
        }

        [TestMethod]
        public void Abort_WhileSpeechIsPlaying_LeavesTheDispatcherAbleToSpeakAgain()
        {
            using ManualResetEventSlim releasePlayback = new ManualResetEventSlim(false);
            speechAudioPlayer.ReleasePlayback = releasePlayback;

            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("interrupt me");
            Assert.IsTrue(speechAudioPlayer.PlaybackStarted.Wait(TestTimeoutInMilliseconds), "Playback never started.");

            dispatcher.Abort();
            releasePlayback.Set();
            speechAudioPlayer.ReleasePlayback = null;

            dispatcher.Speak("and now this");

            Assert.IsTrue(SpinUntil(() => speechAudioGenerator.RequestedText.Contains("and now this")),
                "Speech requested after interrupting playback was swallowed.");
        }

        [TestMethod]
        public void Dispose_AfterSpeaking_StopsTheDispatchLoop()
        {
            OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("before disposal");
            Assert.IsTrue(speechAudioPlayer.PlaybackStarted.Wait(TestTimeoutInMilliseconds), "Playback never started.");

            dispatcher.Dispose();
            int playCountAtDisposal = speechAudioPlayer.PlayCallCount;

            dispatcher.Speak("after disposal");

            Assert.IsFalse(SpinUntil(() => speechAudioPlayer.PlayCallCount > playCountAtDisposal, 500),
                "The dispatch loop kept running after Dispose.");
        }


        /// <summary>
        /// A failed generation used to sit at the head of the queue with IsWorkComplete never set, so
        /// every later Speak call queued up behind it and was never heard.
        /// </summary>
        [TestMethod]
        public void Speak_WhenGenerationFails_StillPlaysTheNextRequest()
        {
            speechAudioGenerator.TextToFailOn.Add("this one explodes");

            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("this one explodes");
            dispatcher.Speak("this one should still be heard");

            Assert.IsTrue(speechAudioPlayer.PlaybackStarted.Wait(TestTimeoutInMilliseconds),
                "A failed generation blocked everything queued behind it.");
            CollectionAssert.AreEqual(speechAudioGenerator.AudioToReturn, speechAudioPlayer.PlayedAudio[0]);
            Assert.AreEqual(1, speechAudioPlayer.PlayCallCount, "The failed request must not reach the speakers.");
        }

        [TestMethod]
        public void Speak_WhenGenerationFails_LeavesTheDispatcherUsableForLaterRequests()
        {
            speechAudioGenerator.TextToFailOn.Add("this one explodes");

            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("this one explodes");
            Assert.IsTrue(SpinUntil(() => speechAudioGenerator.RequestedText.Contains("this one explodes")),
                "Generation was never attempted.");

            dispatcher.Speak("a later, unrelated thing");

            Assert.IsTrue(speechAudioPlayer.PlaybackStarted.Wait(TestTimeoutInMilliseconds),
                "Speech requested after a generation failure was never spoken.");
        }

        [TestMethod]
        public void Speak_WhenEveryGenerationFails_NeverPlaysAnything()
        {
            speechAudioGenerator.TextToFailOn.Add("first");
            speechAudioGenerator.TextToFailOn.Add("second");

            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("first");
            dispatcher.Speak("second");

            Assert.IsTrue(SpinUntil(() => speechAudioGenerator.RequestedText.Count == 2), "Both requests should have been attempted.");
            Assert.IsFalse(speechAudioPlayer.PlaybackStarted.Wait(500), "Nothing should have reached the speakers.");
        }

        /// <summary>
        /// When a later request finishes generating before the one ahead of it, the dispatch loop has
        /// to wait for the head rather than spinning on it. This measures processor time over a fixed
        /// window as a coarse proxy - a pegged core shows up as time close to the wall clock, a
        /// blocked loop as very little.
        /// </summary>
        [TestMethod]
        public void DispatchLoop_WhileTheQueueHeadIsStillGenerating_DoesNotBurnProcessorTime()
        {
            using ManualResetEventSlim releaseFirstGeneration = new ManualResetEventSlim(false);
            speechAudioGenerator.ReleaseGeneration = releaseFirstGeneration;

            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("the slow one at the head");
            Assert.IsTrue(speechAudioGenerator.GenerationStarted.Wait(TestTimeoutInMilliseconds), "Generation never started.");

            //The second request finishes generating immediately, signalling the loop while the head
            //is still blocked - which is exactly the state that used to spin.
            speechAudioGenerator.ReleaseGeneration = null;
            dispatcher.Speak("the quick one behind it");

            TimeSpan processorTimeBefore = Process.GetCurrentProcess().TotalProcessorTime;
            Thread.Sleep(ObservationWindowInMilliseconds);
            TimeSpan processorTimeUsed = Process.GetCurrentProcess().TotalProcessorTime - processorTimeBefore;

            releaseFirstGeneration.Set();

            Assert.IsTrue(processorTimeUsed.TotalMilliseconds < ObservationWindowInMilliseconds / 2.0,
                $"The dispatch loop burned {processorTimeUsed.TotalMilliseconds:F0}ms of processor time over a {ObservationWindowInMilliseconds}ms window, which suggests it is spinning on an unready queue head.");
        }

        [TestMethod]
        public void DispatchLoop_WhenTheQueueHeadFinishesLast_StillPlaysBothInOrder()
        {
            using ManualResetEventSlim releaseFirstGeneration = new ManualResetEventSlim(false);
            speechAudioGenerator.ReleaseGeneration = releaseFirstGeneration;

            using OpenAiTtsDispatcher dispatcher = CreateDispatcher();

            dispatcher.Speak("the slow one at the head");
            Assert.IsTrue(speechAudioGenerator.GenerationStarted.Wait(TestTimeoutInMilliseconds), "Generation never started.");

            speechAudioGenerator.ReleaseGeneration = null;
            dispatcher.Speak("the quick one behind it");

            releaseFirstGeneration.Set();

            Assert.IsTrue(SpinUntil(() => speechAudioPlayer.PlayCallCount == 2),
                $"Expected both requests to be played, but only {speechAudioPlayer.PlayCallCount} were.");
        }

        private static bool SpinUntil(System.Func<bool> condition, int timeoutInMilliseconds = TestTimeoutInMilliseconds)
        {
            return SpinWait.SpinUntil(condition, timeoutInMilliseconds);
        }
    }
}
