using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Logging;

using NAudio.Wave;

using StarmaidIntegrationComputer.Thalassa.Settings;

namespace StarmaidIntegrationComputer.Thalassa.SpeechSynthesis
{
    /// <summary>
    /// The real speaker output. Lifted out of OpenAiTtsDispatcher.OutputSpeech unchanged, including
    /// the hundred-millisecond poll of the playback state and the behaviour of returning quietly
    /// rather than throwing when an abort lands mid-playback.
    /// </summary>
    public class DirectSoundSpeechAudioPlayer : ISpeechAudioPlayer
    {
        private const int PlaybackPollIntervalInMilliseconds = 100;

        private readonly ILogger<DirectSoundSpeechAudioPlayer> logger;
        private readonly ThalassaSettings thalassaSettings;

        public DirectSoundSpeechAudioPlayer(ILogger<DirectSoundSpeechAudioPlayer> logger, ThalassaSettings thalassaSettings)
        {
            this.logger = logger;
            this.thalassaSettings = thalassaSettings;
        }

        public async Task PlayAsync(byte[] speechAudio, CancellationToken abortToken)
        {
            logger.LogInformation("Outputting speechResult to speakers.");

            using MemoryStream memoryStream = new MemoryStream(speechAudio);
            using Mp3FileReader mp3FileReader = new Mp3FileReader(memoryStream);

            DirectSoundDeviceInfo? outputDevice = DirectSoundOut.Devices.FirstOrDefault(device => device.Description.Contains(thalassaSettings.AudioDeviceName));
            Guid outputDeviceGuid = outputDevice?.Guid ?? DirectSoundOut.DSDEVID_DefaultPlayback;

            string outputDeviceLogInfo = outputDevice != null ? $"Speaking on output device {outputDevice.Description}" : "No specified output device found, speaking on the Windows default audio device.";
            logger.LogInformation(outputDeviceLogInfo);

            using DirectSoundOut directSoundOut = new DirectSoundOut(outputDeviceGuid);
            directSoundOut.Volume = 1f;
            directSoundOut.Init(mp3FileReader);

            if (abortToken.IsCancellationRequested)
            {
                logger.LogInformation("Speech abort requested; aborting speech from OpenAI TTS.");

                return;
            }

            directSoundOut.Play();

            while (directSoundOut.PlaybackState == PlaybackState.Playing)
            {
                if (abortToken.IsCancellationRequested)
                {
                    logger.LogInformation("Speech abort requested; aborting speech from OpenAI TTS.");

                    return;
                }

                await Task.Delay(PlaybackPollIntervalInMilliseconds);
            }

            logger.LogInformation("Finished outputting speechResult to speakers.");
        }
    }
}
