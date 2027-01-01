using StarmaidIntegrationComputer.Thalassa.WakeWordProcessor;

namespace StarmaidIntegrationComputer.Thalassa.Tests
{
    internal sealed class FakeWakeWordProcessorFactory : IWakeWordProcessorFactory
    {
        private readonly FakeWakeWordProcessor processor;

        public FakeWakeWordProcessorFactory(FakeWakeWordProcessor processor)
        {
            this.processor = processor;
        }

        public WakeWordProcessorBase Processor { get { return processor; } }
    }
}
