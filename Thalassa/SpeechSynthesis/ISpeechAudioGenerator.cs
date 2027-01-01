namespace StarmaidIntegrationComputer.Thalassa.SpeechSynthesis
{
    /// <summary>
    /// Turns text into playable speech audio.
    /// </summary>
    /// <remarks>
    /// Split out of <see cref="OpenAiTtsDispatcher"/> so its queueing and abort logic can be
    /// exercised without making a real call to OpenAI.
    /// </remarks>
    public interface ISpeechAudioGenerator
    {
        /// <summary>
        /// Blocks until the audio is ready. Called from a worker task, never from the dispatch loop.
        /// </summary>
        byte[] GenerateSpeech(string textToSpeak);
    }
}
