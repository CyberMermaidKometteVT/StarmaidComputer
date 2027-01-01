using System.Threading;
using System.Threading.Tasks;

namespace StarmaidIntegrationComputer.Thalassa.SpeechSynthesis
{
    /// <summary>
    /// Plays speech audio out of a speaker.
    /// </summary>
    /// <remarks>
    /// Split out of <see cref="OpenAiTtsDispatcher"/> so its dispatch and abort logic can be
    /// tested without opening a real audio device.
    /// </remarks>
    public interface ISpeechAudioPlayer
    {
        /// <summary>
        /// Completes when playback finishes, or early if <paramref name="abortToken"/> is cancelled.
        /// Cancellation is expected to return rather than throw, which is how the previous inline
        /// implementation behaved.
        /// </summary>
        Task PlayAsync(byte[] speechAudio, CancellationToken abortToken);
    }
}
