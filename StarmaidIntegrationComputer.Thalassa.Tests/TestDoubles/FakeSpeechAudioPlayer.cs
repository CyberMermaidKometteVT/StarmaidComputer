using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;

namespace StarmaidIntegrationComputer.Thalassa.Tests
{
    /// <summary>
    /// Records what reached the speakers instead of opening an audio device, and can be held mid
    /// playback so a test can abort while speech is actually playing.
    /// </summary>
    internal sealed class FakeSpeechAudioPlayer : ISpeechAudioPlayer
    {
        private readonly List<byte[]> playedAudioUseAccessorOnly = new List<byte[]>();
        private readonly object playedAudioLocker = new object();

        /// <summary>
        /// Set as soon as playback begins, so a test can act at a known point rather than sleeping.
        /// </summary>
        public ManualResetEventSlim PlaybackStarted { get; } = new ManualResetEventSlim(false);

        /// <summary>
        /// Left unset, playback returns immediately. Set it, and playback blocks until released.
        /// </summary>
        public ManualResetEventSlim? ReleasePlayback { get; set; }

        /// <summary>
        /// Whether the most recent playback saw its abort token cancelled before it returned.
        /// </summary>
        public bool WasAbortTokenCancelledDuringPlayback { get; private set; }

        public int PlayCallCount
        {
            get
            {
                lock (playedAudioLocker)
                {
                    return playedAudioUseAccessorOnly.Count;
                }
            }
        }

        public IReadOnlyList<byte[]> PlayedAudio
        {
            get
            {
                lock (playedAudioLocker)
                {
                    return playedAudioUseAccessorOnly.ToArray();
                }
            }
        }

        public Task PlayAsync(byte[] speechAudio, CancellationToken abortToken)
        {
            lock (playedAudioLocker)
            {
                playedAudioUseAccessorOnly.Add(speechAudio);
            }

            PlaybackStarted.Set();
            ReleasePlayback?.Wait();

            WasAbortTokenCancelledDuringPlayback = abortToken.IsCancellationRequested;

            return Task.CompletedTask;
        }
    }
}
