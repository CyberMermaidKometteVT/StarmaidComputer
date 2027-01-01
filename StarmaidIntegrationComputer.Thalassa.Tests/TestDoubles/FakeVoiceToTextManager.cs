using System.Threading.Tasks;

using StarmaidIntegrationComputer.Thalassa.VoiceToText;

namespace StarmaidIntegrationComputer.Thalassa.Tests
{
    /// <summary>
    /// Counts the listening calls ThalassaCore makes instead of opening a microphone.
    /// </summary>
    internal sealed class FakeVoiceToTextManager : IVoiceToTextManager
    {
        public int CancelCurrentListeningCallCount { get; private set; }

        public int ConcludeCurrentListeningCallCount { get; private set; }

        public int StartListeningAndInterpretCallCount { get; private set; }

        public string InterpretedSpeech { get; set; } = string.Empty;

        public Task<string> StartListeningAndInterpret(string context = "")
        {
            StartListeningAndInterpretCallCount++;

            return Task.FromResult(InterpretedSpeech);
        }

        public void CancelCurrentListening()
        {
            CancelCurrentListeningCallCount++;
        }

        public void ConcludeCurrentListening()
        {
            ConcludeCurrentListeningCallCount++;
        }
    }
}
