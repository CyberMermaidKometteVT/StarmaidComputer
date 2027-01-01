using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;

namespace StarmaidIntegrationComputer.Tests
{
    /// <summary>
    /// An <see cref="ISpeechComputer"/> that records what would have been said out loud instead of
    /// saying it, and lets a test raise the speech events by hand.
    /// </summary>
    /// <remarks>
    /// The real SpeechComputer builds a SAPI synthesizer and selects a named Windows voice in its
    /// constructor, so it cannot be used here.
    /// </remarks>
    internal sealed class RecordingSpeechComputer : ISpeechComputer
    {
        private readonly List<string> spokenTextUseAccessorOnly = new List<string>();
        private readonly object spokenTextLocker = new object();

        public bool IsSpeaking { get; set; }

        public int CancelSpeechCallCount { get; private set; }

        public event Action? SpeechStarting;

        public event Action? SpeechCompleted;

        /// <summary>
        /// A copy, because commands speak from whichever thread they finished on.
        /// </summary>
        public IReadOnlyList<string> SpokenText
        {
            get
            {
                lock (spokenTextLocker)
                {
                    return spokenTextUseAccessorOnly.ToArray();
                }
            }
        }

        public void Speak(string text)
        {
            lock (spokenTextLocker)
            {
                spokenTextUseAccessorOnly.Add(text);
            }
        }

        public Task SpeakFakeAsync(string text)
        {
            Speak(text);

            return Task.CompletedTask;
        }

        public void CancelSpeech()
        {
            CancelSpeechCallCount++;
        }

        public void RaiseSpeechStarting()
        {
            SpeechStarting?.Invoke();
        }

        public void RaiseSpeechCompleted()
        {
            SpeechCompleted?.Invoke();
        }
    }
}
