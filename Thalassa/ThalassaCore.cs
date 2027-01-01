using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using StarmaidIntegrationComputer.Common.DataStructures.Audience;
using StarmaidIntegrationComputer.Common.Settings;
using StarmaidIntegrationComputer.Common.TasksAndExecution;
using StarmaidIntegrationComputer.Thalassa.Settings;
using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;
using StarmaidIntegrationComputer.Thalassa.VoiceToText;
using StarmaidIntegrationComputer.Thalassa.WakeWordProcessor;

namespace StarmaidIntegrationComputer.Thalassa
{
    public class ThalassaCore : IDisposable
    {
        private readonly IVoiceToTextManager voiceToTextManager;
        private readonly ThalassaSettings settings;
        private readonly AudienceRegistry audienceRegistry;
        private readonly StreamerProfileSettings streamerProfileSettings;
        private readonly ISpeechComputer speechComputer;

        private readonly WakeWordProcessorBase wakeWordProcessor;

        private bool isListening = false;

        public bool IsListening
        {
            get { return isListening; }
            set
            {
                isListening = value;
                IsListeningChangedHandlers.Invoke();
            }
        }

        public Action<string>? DisplayInput { get; set; }
        public Action<string>? SpeechInterpreted { get; set; }
        public Action? AbortCommandIssued { get; set; }

        /// <summary>
        /// Never null. It starts as a no-op logger because the logger factory is assigned after
        /// construction, and several paths here - an abort arriving over UDP during startup, for
        /// one - can run before that assignment happens.
        /// </summary>
        private ILogger<ThalassaCore> Logger { get; set; } = NullLogger<ThalassaCore>.Instance;

        private ILoggerFactory? loggerFactory;
        public ILoggerFactory? LoggerFactory
        {
            get { return loggerFactory; }
            set
            {
                loggerFactory = value;
                Logger = loggerFactory?.CreateLogger<ThalassaCore>() ?? NullLogger<ThalassaCore>.Instance;
            }
        }

        public List<Action> StartingListeningHandlers { get; } = new List<Action>();
        public List<Action> StoppingListeningHandlers { get; } = new List<Action>();
        public List<Action> IsListeningChangedHandlers { get; } = new List<Action>();

        public ThalassaCore(IVoiceToTextManager voiceToTextManager, ThalassaSettings settings, AudienceRegistry audienceRegistry, IWakeWordProcessorFactory wakeWordProcessorFactory, StreamerProfileSettings streamerProfileSettings, ISpeechComputer speechComputer)
        {
            this.voiceToTextManager = voiceToTextManager;
            this.settings = settings;
            this.audienceRegistry = audienceRegistry;
            this.wakeWordProcessor = wakeWordProcessorFactory.Processor;
            this.streamerProfileSettings = streamerProfileSettings;
            this.speechComputer = speechComputer;

            wakeWordProcessor.OnWakeWordHeard = WakeWordHeard;
            wakeWordProcessor.OnCancelListeningHeard = CancelCurrentListening;
            wakeWordProcessor.OnAbortCommandHeard = AbortCommandHeard;

            wakeWordProcessor.DisplayIfAble = DisplayIfAble;
        }

        private void WakeWordHeard()
        {
            Logger.LogInformation("Listening for speech...");

            string context = GetContextForVoiceInterpretation();
            voiceToTextManager.StartListeningAndInterpret(context).ContinueWith(ReactToSpeech);
            StartingListeningHandlers.Invoke();
        }

        private void AbortCommandHeard()
        {
            //Phrased differently from the wake word processor's own detection message, which reads
            //"Abort command phrase identified!" - having both log the same line made a single abort
            //look like it had fired twice.
            Logger.LogInformation("Abort phrase heard; aborting commands and leaving listening running.");

            //Deliberately does not cancel listening. Aborting a command and telling Thalassa to stop
            //listening are separate intents with separate phrases - CancelListeningPhrases covers the
            //latter - and saying "belay that" should not also deafen her mid-conversation.
            AbortCommand();
        }

        /// <summary>
        /// Fires the abort behavior, if anything has wired it up. Shared by the wake word and the
        /// remote control paths so both degrade the same way when nothing is listening, rather than
        /// one of them throwing.
        /// </summary>
        public void AbortCommand()
        {
            if (AbortCommandIssued == null)
            {
                Logger.LogWarning("Abort requested, but its behavior has not been wired up!");

                return;
            }

            Logger.LogInformation("Aborting commands!");
            AbortCommandIssued();
        }

        public void Dispose()
        {
            wakeWordProcessor.Dispose();
        }

        public void StartListening()
        {
            if (IsListening)
            {
                return;
            }

            IsListening = true;
            wakeWordProcessor.StartListening();

            Logger.LogInformation($"{streamerProfileSettings.AiName} is listening...");
        }

        public void StopListening()
        {
            if (!IsListening)
            {
                return;
            }

            IsListening = false;
            wakeWordProcessor.StopListening();

            Logger.LogInformation($"{streamerProfileSettings.AiName} is sleeping...");
        }

        public void CancelCurrentListening()
        {
            voiceToTextManager.CancelCurrentListening();
        }

        public void ConcludeCurrentListening()
        {
            voiceToTextManager.ConcludeCurrentListening();
        }

        public void CancelSpeech()
        {
            speechComputer.CancelSpeech();
        }

        private string GetContextForVoiceInterpretation()
        {
            string raidersAsString = string.Join(", ", audienceRegistry.Raiders.Select(raider => raider.RaiderName));
            string chattersAsString = string.Join(", ", audienceRegistry.Chatters.Select(chatter => chatter.ChatterName));
            string viewersAsString = string.Join(", ", audienceRegistry.Viewers);
            string context = $"This transcript is interpreting the spoken communication between {streamerProfileSettings.StreamerName}, {streamerProfileSettings.StreamerDescription}. They will be talking to {streamerProfileSettings.AiName}, their {streamerProfileSettings.AiDescription}. {streamerProfileSettings.StreamerName} is {streamerProfileSettings.StreamerMetaDescription}. It is important that the transcription correctly identify usernames, which might have weird capitalization, numbers, and special characters.  Those special characters might sound like the word describing those character like \"ampersand\" for &, they might sound like other letters they're meant to represent like \"L\" for \"1\", or might be entirely silent, like an \"_\"!  Also, consider raiders before chatters, and chatters before viewers.\r\nRecent raiders: {raidersAsString}\r\nRecent chatters: {chattersAsString}\r\nCurrent viewers: {viewersAsString}\r\n\r\nHere are some examples, which will be in the format: \"PROMPT: (prompt) | INPUT: (speech that's been interpreted to text) | OUTPUT: (the expected response)\r\nPROMPT: Current viewers: CyberMermaidKomette_VT | INPUT: Cyber Mermaid Komette VT | OUTPUT: CyberMermaidKomette_VT\r\nPROMPT: Recent chatters: damien_verde_ch | INPUT: Damien Verde C H | damien_verde_ch";
            return context;
        }

        private void ReactToSpeech(Task<string> completeInterpretationTask)
        {
            StoppingListeningHandlers.Invoke();

            //Bad case! :(
            if (completeInterpretationTask.Exception != null)
            {
                string errorMessage = $"Error interpreting speech! Error message: {completeInterpretationTask.Exception.Message}";
                Logger.LogError(completeInterpretationTask.Exception, errorMessage);
                DisplayIfAble(errorMessage);
                return;
            }

            //Bypassing case: Abort issued
            if (completeInterpretationTask.Status == TaskStatus.Canceled)
            {
                string abortMessage = $"CANCEL ISSUED, NOT INTERPRETING SPEECH";
                Logger.LogInformation(abortMessage);
                DisplayIfAble(abortMessage);
                return;
            }

            Logger.LogInformation($"Speech after the wake word: {completeInterpretationTask.Result}");

            //Bypassing case: Already listening, not requeuing!  ^.^,
            if (completeInterpretationTask.Result == VoiceToTextManager.ALREADY_LISTENING_RESULT)
            {
                Logger.LogInformation($"Skipping interpreting the speech, as we were already interpreting it in a different task!`");
                return;
            }

            //Good case! :D
            DisplayIfAble($"OpenAI heard: {completeInterpretationTask.Result}");
            SpeechInterpreted(completeInterpretationTask.Result);
        }

        private void DisplayIfAble(string textToDisplay)
        {
            if (DisplayInput != null)
            {
                DisplayInput(textToDisplay);
                //Consider throwing an error if DisplayInput is unset
            }
        }

    }
}