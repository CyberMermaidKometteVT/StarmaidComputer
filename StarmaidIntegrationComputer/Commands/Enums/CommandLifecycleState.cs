namespace StarmaidIntegrationComputer.Commands.Enums
{
    /// <summary>
    /// Where a command is in its life. The distinction that matters most for aborting is
    /// <see cref="WaitingToExecute"/> versus <see cref="Executing"/> - only the former can be stopped
    /// outright.
    /// </summary>
    public enum CommandLifecycleState
    {
        /// <summary>
        /// Constructed, but Execute() has not been called, or validation rejected it.
        /// </summary>
        NotStarted,

        /// <summary>
        /// Inside its delay window, not yet doing anything. An abort stops it cleanly from here.
        /// </summary>
        WaitingToExecute,

        /// <summary>
        /// Its delay elapsed and its work is in flight. An abort can only request cancellation.
        /// </summary>
        Executing,

        /// <summary>
        /// Its work ran to the end without throwing.
        /// </summary>
        Completed,

        /// <summary>
        /// It was stopped before executing, or it honoured its abort token partway through.
        /// </summary>
        Aborted,

        /// <summary>
        /// Its work threw.
        /// </summary>
        Failed
    }
}
