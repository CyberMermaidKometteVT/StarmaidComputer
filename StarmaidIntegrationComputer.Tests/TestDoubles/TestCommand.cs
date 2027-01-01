using System;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Logging.Abstractions;

using StarmaidIntegrationComputer.Commands;
using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;

namespace StarmaidIntegrationComputer.Tests
{
    /// <summary>
    /// A command whose body the test supplies, so the lifecycle can be driven deliberately -
    /// including holding the command mid-execution while an abort is issued, which is the only way
    /// to reach the interesting half of the abort behaviour.
    /// </summary>
    internal sealed class TestCommand : CommandBase
    {
        private readonly Func<CancellationToken, Task> commandBody;
        private int performCommandCallCountUseAccessorOnly = 0;

        /// <summary>
        /// Set as soon as the command body begins, so a test can abort at a known point rather than
        /// racing the execution delay.
        /// </summary>
        public ManualResetEventSlim PerformCommandStarted { get; } = new ManualResetEventSlim(false);

        public bool ValidationResult { get; set; } = true;

        public int PerformCommandCallCount
        {
            get { return Volatile.Read(ref performCommandCallCountUseAccessorOnly); }
        }

        public TestCommand(ISpeechComputer speechComputer, Func<CancellationToken, Task> commandBody)
            : base(NullLogger<CommandBase>.Instance, speechComputer)
        {
            this.commandBody = commandBody;
        }

        protected override bool ValidateState()
        {
            return ValidationResult;
        }

        protected override async Task PerformCommandAsync(CancellationToken abortToken)
        {
            Interlocked.Increment(ref performCommandCallCountUseAccessorOnly);
            PerformCommandStarted.Set();

            await commandBody(abortToken);
        }
    }
}
