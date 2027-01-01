using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;

using Microsoft.Extensions.Logging;

using StarmaidIntegrationComputer.Commands.Enums;
using StarmaidIntegrationComputer.Common.TasksAndExecution;
using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;

namespace StarmaidIntegrationComputer.Commands
{
    public abstract class CommandBase
    {
        private int delayInMillisecondsUsePropertyOnly = 10 * 1000;

        /// <summary>
        /// How long the command waits before it actually runs - the window in which an abort can stop
        /// it outright. Setting this after the delay has elapsed has no effect.
        /// </summary>
        public int DelayInMilliseconds
        {
            get { return delayInMillisecondsUsePropertyOnly; }
            set
            {
                lock (stateLocker)
                {
                    delayInMillisecondsUsePropertyOnly = value;

                    if (!isExecutionTimerDisposed)
                    {
                        executionTimer.Interval = value;
                    }
                }
            }
        }

        public CommandLifecycleState State
        {
            get
            {
                lock (stateLocker)
                {
                    return stateUsePropertyOnly;
                }
            }
        }

        public bool IsRunning
        {
            get
            {
                CommandLifecycleState currentState = State;

                return currentState == CommandLifecycleState.WaitingToExecute || currentState == CommandLifecycleState.Executing;
            }
        }

        public bool IsCompleted { get { return State == CommandLifecycleState.Completed; } }

        public List<Action<CommandBase>> OnCompleteActions { get; private set; } = new List<Action<CommandBase>>();

        public List<Action<CommandBase>> OnAbortActions { get; private set; } = new List<Action<CommandBase>>();

        /// <summary>
        /// Fired when the command threw while executing. Kept separate from
        /// <see cref="OnCompleteActions"/> so a failure can still be cleaned up without also being
        /// reported to the streamer as a success.
        /// </summary>
        public List<Action<CommandBase>> OnFailedActions { get; private set; } = new List<Action<CommandBase>>();

        public string? CompletedText { get; protected set; }

        private readonly System.Timers.Timer executionTimer;
        private readonly ILogger<CommandBase> logger;
        protected readonly ISpeechComputer speechComputer;

        private readonly CancellationTokenSource abortCancellationTokenSource = new CancellationTokenSource();
        private readonly object stateLocker = new object();
        private CommandLifecycleState stateUsePropertyOnly = CommandLifecycleState.NotStarted;
        private bool isExecutionTimerDisposed = false;

        /// <summary>
        /// Cancelled when this command is aborted. Commands that can be interrupted partway through
        /// should observe it - at minimum by calling ThrowIfCancellationRequested() immediately
        /// before anything irreversible, so that an abort during execution actually stops the command
        /// instead of merely being reported.
        /// </summary>
        protected CancellationToken AbortToken { get { return abortCancellationTokenSource.Token; } }

        protected CommandBase(ILogger<CommandBase> logger, ISpeechComputer speechComputer)
        {
            this.logger = logger;
            this.speechComputer = speechComputer;

            //AutoReset off: this timer is a one-shot delay, and a repeating one used to be able to
            //run the command more than once.
            executionTimer = new System.Timers.Timer();
            executionTimer.AutoReset = false;
            executionTimer.Interval = delayInMillisecondsUsePropertyOnly;
            executionTimer.Elapsed += Timer_Elapsed;

            CompletedText = $"{Environment.NewLine}{(char)0xa6} Command completed: {this.GetType().Name} {(char)0xa6}";
        }

        public void Execute()
        {
            if (!ValidateState())
            {
                //Validation speaks its own explanation, so nothing is said here - but the command
                //still has to reach a terminal state, or it sits in the executing list forever and
                //permanently inflates the abort button.
                if (TryTransitionToTerminalState(CommandLifecycleState.NotStarted, CommandLifecycleState.Failed))
                {
                    logger.LogInformation($"Command rejected by its own validation, so it will not run: {this.GetType().Name}");
                    OnFailedActions.Invoke(this);
                }

                return;
            }

            lock (stateLocker)
            {
                //An abort can land between this command being queued and being executed, so starting
                //is only valid from a standing start.
                if (stateUsePropertyOnly != CommandLifecycleState.NotStarted)
                {
                    return;
                }

                stateUsePropertyOnly = CommandLifecycleState.WaitingToExecute;
                executionTimer.Start();
            }
        }

        protected virtual bool ValidateState()
        {
            return true;
        }

        /// <summary>
        /// Stops the command outright if its delay has not elapsed yet; otherwise asks the running
        /// command to stop via its abort token. The return value says which of those happened, so
        /// callers can report honestly rather than claiming everything stopped.
        /// </summary>
        public CommandAbortResult Abort()
        {
            bool wasAbortedBeforeExecution = false;

            lock (stateLocker)
            {
                switch (stateUsePropertyOnly)
                {
                    case CommandLifecycleState.NotStarted:
                    case CommandLifecycleState.WaitingToExecute:
                        stateUsePropertyOnly = CommandLifecycleState.Aborted;
                        StopAndDisposeExecutionTimerWhileLocked();
                        wasAbortedBeforeExecution = true;
                        break;

                    case CommandLifecycleState.Executing:
                        break;

                    default:
                        return CommandAbortResult.AlreadyFinished;
                }
            }

            //Deliberately outside the lock - Cancel() runs any registered callbacks synchronously on
            //this thread, and holding the state lock while that happens invites a deadlock.
            abortCancellationTokenSource.Cancel();

            if (wasAbortedBeforeExecution)
            {
                logger.LogInformation($"Command aborted before it started: {this.GetType().Name}");
                OnAbortActions.Invoke(this);

                return CommandAbortResult.AbortedBeforeExecution;
            }

            logger.LogInformation($"Abort requested, but this command is already executing: {this.GetType().Name}");

            return CommandAbortResult.CancellationRequestedWhileExecuting;
        }

        private async void Timer_Elapsed(object? sender, ElapsedEventArgs e)
        {
            lock (stateLocker)
            {
                //Guards both against running twice (hitting a breakpoint used to make that happen)
                //and against a command that was aborted during its delay.
                if (stateUsePropertyOnly != CommandLifecycleState.WaitingToExecute)
                {
                    return;
                }

                stateUsePropertyOnly = CommandLifecycleState.Executing;
                StopAndDisposeExecutionTimerWhileLocked();
            }

            //async void is unavoidable for a Timer.Elapsed handler, so everything has to be caught
            //here - there is nothing above us that could observe a faulted task. Exactly one of the
            //three outcome lists below fires, which is what stops an aborted command from also
            //reporting itself as completed.
            try
            {
                await PerformCommandAsync(AbortToken);
            }
            catch (OperationCanceledException) when (abortCancellationTokenSource.IsCancellationRequested)
            {
                if (TryTransitionToTerminalState(CommandLifecycleState.Executing, CommandLifecycleState.Aborted))
                {
                    logger.LogInformation($"Command stopped partway through by an abort: {this.GetType().Name}");
                    OnAbortActions.Invoke(this);
                }

                return;
            }
            catch (Exception ex)
            {
                if (TryTransitionToTerminalState(CommandLifecycleState.Executing, CommandLifecycleState.Failed))
                {
                    string errorSummary = $"Failed to execute command: {ex.Message}.  See log for additional details.";
                    logger.LogError(ex, errorSummary);
                    speechComputer.Speak(errorSummary);
                    OnFailedActions.Invoke(this);
                }

                return;
            }

            if (TryTransitionToTerminalState(CommandLifecycleState.Executing, CommandLifecycleState.Completed))
            {
                OnCompleteActions.Invoke(this);
            }
        }

        private bool TryTransitionToTerminalState(CommandLifecycleState expectedCurrentState, CommandLifecycleState terminalState)
        {
            lock (stateLocker)
            {
                //The expected-current-state check is what makes the outcome lists mutually exclusive:
                //whichever path gets here first wins, and the losers report nothing.
                if (stateUsePropertyOnly != expectedCurrentState)
                {
                    return false;
                }

                stateUsePropertyOnly = terminalState;

                return true;
            }
        }

        private void StopAndDisposeExecutionTimerWhileLocked()
        {
            if (isExecutionTimerDisposed)
            {
                return;
            }

            isExecutionTimerDisposed = true;
            executionTimer.Stop();
            executionTimer.Dispose();
        }

        protected abstract Task PerformCommandAsync(CancellationToken abortToken);
    }
}
