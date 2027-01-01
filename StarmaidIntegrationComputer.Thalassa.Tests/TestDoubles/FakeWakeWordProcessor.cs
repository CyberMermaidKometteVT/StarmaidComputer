using Microsoft.Extensions.Logging.Abstractions;

using StarmaidIntegrationComputer.Common.Settings;
using StarmaidIntegrationComputer.Thalassa.WakeWordProcessor;

namespace StarmaidIntegrationComputer.Thalassa.Tests
{
    /// <summary>
    /// A wake word processor that never touches a microphone, and lets a test raise the phrase
    /// callbacks by hand.
    /// </summary>
    internal sealed class FakeWakeWordProcessor : WakeWordProcessorBase
    {
        public int StartListeningCallCount { get; private set; }

        public int StopListeningCallCount { get; private set; }

        public FakeWakeWordProcessor(StreamerProfileSettings streamerProfileSettings)
            : base(NullLogger<WakeWordProcessorBase>.Instance, streamerProfileSettings)
        {
        }

        public void RaiseAbortCommandHeard()
        {
            OnAbortCommandHeard();
        }

        public void RaiseWakeWordHeard()
        {
            OnWakeWordHeard();
        }

        public override void StartListening()
        {
            StartListeningCallCount++;
            IsListening = true;
        }

        public override void StopListening()
        {
            StopListeningCallCount++;
            IsListening = false;
        }

        public override void Dispose()
        {
        }
    }
}
