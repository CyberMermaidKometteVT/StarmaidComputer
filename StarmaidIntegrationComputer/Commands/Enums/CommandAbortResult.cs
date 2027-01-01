namespace StarmaidIntegrationComputer.Commands.Enums
{
    /// <summary>
    /// What actually happened when a command was asked to abort. A command can only be stopped
    /// outright while it is still inside its delay window; once it is executing, all an abort can do
    /// is ask, which is why the two cases have to be reported differently.
    /// </summary>
    public enum CommandAbortResult
    {
        /// <summary>
        /// The command had already completed, failed, or been aborted - nothing was done.
        /// </summary>
        AlreadyFinished,

        /// <summary>
        /// The command never ran, and now never will.
        /// </summary>
        AbortedBeforeExecution,

        /// <summary>
        /// The command was already executing. Cancellation has been requested, but whether it
        /// actually stops depends on whether the command honours its abort token.
        /// </summary>
        CancellationRequestedWhileExecuting
    }
}
