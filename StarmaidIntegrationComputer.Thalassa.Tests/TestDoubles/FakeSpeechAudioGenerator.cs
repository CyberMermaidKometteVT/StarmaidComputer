using System;
using System.Collections.Generic;
using System.Threading;

using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;

namespace StarmaidIntegrationComputer.Thalassa.Tests
{
    /// <summary>
    /// Hands back fixed bytes instead of calling OpenAI, and can be held open so a test can abort
    /// while generation is still in flight.
    /// </summary>
    internal sealed class FakeSpeechAudioGenerator : ISpeechAudioGenerator
    {
        private readonly List<string> requestedTextUseAccessorOnly = new List<string>();
        private readonly object requestedTextLocker = new object();

        /// <summary>
        /// Left unset, generation returns immediately. Set it, and generation blocks until released.
        /// </summary>
        public ManualResetEventSlim? ReleaseGeneration { get; set; }

        public ManualResetEventSlim GenerationStarted { get; } = new ManualResetEventSlim(false);

        public byte[] AudioToReturn { get; set; } = new byte[] { 1, 2, 3 };

        /// <summary>
        /// Text listed here makes generation throw, standing in for a failed call to OpenAI.
        /// </summary>
        public HashSet<string> TextToFailOn { get; } = new HashSet<string>();

        public IReadOnlyList<string> RequestedText
        {
            get
            {
                lock (requestedTextLocker)
                {
                    return requestedTextUseAccessorOnly.ToArray();
                }
            }
        }

        public byte[] GenerateSpeech(string textToSpeak)
        {
            lock (requestedTextLocker)
            {
                requestedTextUseAccessorOnly.Add(textToSpeak);
            }

            GenerationStarted.Set();
            ReleaseGeneration?.Wait();

            if (TextToFailOn.Contains(textToSpeak))
            {
                throw new InvalidOperationException($"Speech generation failed for \"{textToSpeak}\".");
            }

            return AudioToReturn;
        }
    }
}
