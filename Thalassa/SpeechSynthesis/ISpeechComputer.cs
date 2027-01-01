using System;
using System.Threading.Tasks;

namespace StarmaidIntegrationComputer.Thalassa.SpeechSynthesis
{
    /// <summary>
    /// Says things out loud, stops saying them, and reports when speech starts and finishes.
    /// </summary>
    /// <remarks>
    /// Depending on this rather than on <see cref="SpeechComputer"/> also keeps callers testable -
    /// the concrete class builds a real SAPI synthesizer in its constructor and selects a named
    /// Windows voice, which cannot be done in a unit test.
    /// </remarks>
    public interface ISpeechComputer
    {
        bool IsSpeaking { get; }

        event Action? SpeechStarting;

        event Action? SpeechCompleted;

        void Speak(string text);

        /// <summary>
        /// <see cref="Speak"/> with a Task-shaped signature, for handler lists that expect an
        /// asynchronous delegate. It does not actually await anything.
        /// </summary>
        Task SpeakFakeAsync(string text);

        /// <summary>
        /// Stops whatever is currently being said, and drops anything queued behind it.
        /// </summary>
        void CancelSpeech();
    }
}
