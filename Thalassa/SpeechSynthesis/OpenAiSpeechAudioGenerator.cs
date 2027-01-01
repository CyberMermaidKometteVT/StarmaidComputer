using Microsoft.Extensions.Logging;

using OpenAI;
using OpenAI.Audio;

using StarmaidIntegrationComputer.Thalassa.Settings;

namespace StarmaidIntegrationComputer.Thalassa.SpeechSynthesis
{
    /// <summary>
    /// The real text-to-speech call. Lifted verbatim out of OpenAiTtsDispatcher, including the
    /// hardcoded model and voice - those were already hardcoded and are left that way deliberately,
    /// so this move changes no behaviour. They are an obvious candidate for settings, in line with
    /// the chat model having been pulled out of the code already.
    /// </summary>
    public class OpenAiSpeechAudioGenerator : ISpeechAudioGenerator
    {
        private const string SpeechModelName = "tts-1";

        private readonly ILogger<OpenAiSpeechAudioGenerator> logger;
        private readonly OpenAISensitiveSettings openAISensitiveSettings;

        public OpenAiSpeechAudioGenerator(ILogger<OpenAiSpeechAudioGenerator> logger, OpenAISensitiveSettings openAISensitiveSettings)
        {
            this.logger = logger;
            this.openAISensitiveSettings = openAISensitiveSettings;
        }

        public byte[] GenerateSpeech(string textToSpeak)
        {
            logger.LogInformation("Sending speech to OpenAI TTS.");

            OpenAIClient aiClient = new OpenAIClient(openAISensitiveSettings.OpenAIBearerToken);
            AudioClient audioClient = aiClient.GetAudioClient(SpeechModelName);
            System.ClientModel.ClientResult<BinaryData> speechResult = audioClient.GenerateSpeech(textToSpeak, GeneratedSpeechVoice.Nova);

            logger.LogInformation("Speech mp3 data received from OpenAI TTS.");

            return speechResult.Value.ToArray();
        }
    }
}
