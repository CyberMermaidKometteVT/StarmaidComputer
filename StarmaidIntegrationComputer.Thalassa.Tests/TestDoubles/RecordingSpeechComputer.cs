using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;

namespace StarmaidIntegrationComputer.Thalassa.Tests
{
    /// <summary>
    /// An <see cref="ISpeechComputer"/> that records what would have been said out loud instead of
    /// saying it.
    /// </summary>
    /// <remarks>
    /// Duplicated from the integration computer's test project rather than shared, because the two
    /// test assemblies have no project in common. Worth hoisting into a shared test support project
    /// if a third copy ever appears.
    /// </remarks>
    internal sealed class RecordingSpeechComputer : ISpeechComputer
    {
        private readonly List<string> spokenTextUseAccessorOnly = new List<string>();
        private readonly object spokenTextLocker = new object();

        public bool IsSpeaking { get; set; }

        public int CancelSpeechCallCount { get; private set; }

        public event Action? SpeechStarting;

        public event Action? SpeechCompleted;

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
