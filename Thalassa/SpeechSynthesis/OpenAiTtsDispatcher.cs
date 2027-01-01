using System.Collections.Concurrent;
using System.Threading;

using Microsoft.Extensions.Logging;

using StarmaidIntegrationComputer.Common.TasksAndExecution;

namespace StarmaidIntegrationComputer.Thalassa.SpeechSynthesis
{

    //TODO: Should I genericize this dispatcher? Some kind of MultiProcessSingleOutput thing? That's ... maybe not the name, I dunno...
    // The speech generation and speaker output have moved out to ISpeechAudioGenerator and
    // ISpeechAudioPlayer, which leaves this class as just the queueing and aborting behaviour.
    public class OpenAiTtsDispatcher : IOpenAiTtsDispatcher, IDisposable
    {
        public bool IsSpeaking { get; private set; }

        public Action DoneSpeaking { get; set; } = () => { };

        private readonly ConcurrentQueue<CancellableWorkerTask<byte[]>> processingTasks = new ConcurrentQueue<CancellableWorkerTask<byte[]>>();

        private readonly ILogger<OpenAiTtsDispatcher> logger;
        private readonly ISpeechAudioGenerator speechAudioGenerator;
        private readonly ISpeechAudioPlayer speechAudioPlayer;
        private readonly CancellationTokenSource dispatcherShutdown = new CancellationTokenSource();
        private object isSpeakingLocker = new object();

        private readonly ManualResetEventSlim taskAvailable = new ManualResetEventSlim();


        public OpenAiTtsDispatcher(ILogger<OpenAiTtsDispatcher> logger, ISpeechAudioGenerator speechAudioGenerator, ISpeechAudioPlayer speechAudioPlayer)
        {
            this.logger = logger;
            this.speechAudioGenerator = speechAudioGenerator;
            this.speechAudioPlayer = speechAudioPlayer;

            //Started last on purpose: the loop logs, so it cannot run before logger is assigned.
            Task.Run(StartListeningForSpeechEvents);
        }

        /// <summary>
        /// Ends the dispatch loop. Without this the loop runs for the lifetime of the process,
        /// which is fine for the real application but leaks a task per instance under test.
        /// </summary>
        public void Dispose()
        {
            logger.LogInformation("TTS dispatcher disposing; signalling the dispatch loop to stop.");

            dispatcherShutdown.Cancel();
            taskAvailable.Set();
        }

        public void Speak(string textToSpeak)
        {
            string textToSpeakSummary = SummarizeTextToSpeak(textToSpeak);
            logger.LogInformation($"Speak call received for \"{textToSpeakSummary}\" This will be enqueued soon.");
            lock (isSpeakingLocker)
            {
                //No abort check here on purpose. A Speak call that gets this far arrived after the
                //abort cleared the queue, so it is new speech, not the speech being aborted - and
                //dropping it is how the abort confirmation itself used to go missing.
#pragma warning disable CS8604 // Possible null reference argument.
                CancellableWorkerTask<byte[]>? cancellableTask = null;
                cancellableTask = new CancellableWorkerTask<byte[]>(() => ProcessTextForSpeech(textToSpeak, cancellableTask));
#pragma warning restore CS8604 // Possible null reference argument.

                logger.LogInformation("Komette thinks this might mysteriously not be getting hit when Thalassa is unexpectedly not talking; let's see if it is!");
                //Lock on ProcessingTasks?
                processingTasks.Enqueue(cancellableTask);
                logger.LogInformation($"Speak call for \"{textToSpeakSummary}\" enqueued.");
                IsSpeaking = true;
            }
        }

        public void Abort()
        {
            logger.LogInformation("Aborting TTS.");

            Task[] abortingTasks;
            int abortedTaskCount = 0;

            //Locking processingTasks?
            lock (isSpeakingLocker)
            {
                logger.LogInformation("Aborting TTS - in locker.");

                foreach (CancellableWorkerTask<byte[]> cancelableTask in processingTasks)
                {
                    cancelableTask.CancellationTokenSource.Cancel();
                    abortedTaskCount++;
                }

                abortingTasks = processingTasks
                    .Select(cancellableWorker => cancellableWorker.Task)
                    .ToArray();
                processingTasks.Clear();

                if (abortedTaskCount == 0)
                {
                    //Aborting with nothing in flight - for instance hitting Shut Up while Thalassa is
                    //already quiet - is a no-op, so there is nothing to wait for.
                    taskAvailable.Set();

                    return;
                }

                DoneSpeaking();
            }

            logger.LogInformation($"{abortedTaskCount} speak calls dequeued due to abort.");
            logger.LogInformation($"Waiting for all tasks to exit...");

            Task.WhenAll(abortingTasks)
                .ContinueWith(abortedTasksCompletion =>
                {
                    logger.LogInformation("All speaking tasks have exited.");

                    lock (isSpeakingLocker)
                    {
                        //Only stand down if nothing new was queued while the abort was draining -
                        //otherwise this would report silence over the top of fresh speech.
                        if (processingTasks.IsEmpty)
                        {
                            IsSpeaking = false;
                        }
                    }

                    taskAvailable.Set();
                });
        }

        private static string SummarizeTextToSpeak(string textToSpeak)
        {
            int textToSpeakSummaryLength = textToSpeak.Length > 10 ? 10 : textToSpeak.Length;
            string textToSpeakSummary = textToSpeak.Substring(0, textToSpeakSummaryLength) + (textToSpeakSummaryLength >= 10 ? "..." : "");
            return textToSpeakSummary;
        }

        private async Task StartListeningForSpeechEvents()
        {
            //Loops for the lifetime of the application, or until Dispose is called
            while (!dispatcherShutdown.IsCancellationRequested)
            {
                taskAvailable.Wait();

                //Reset right after waking, before looking at the queue. If the head turns out not
                //to be ready yet - which happens whenever a later Speak call finishes generating
                //first - this loop goes back to blocking instead of spinning a core until the head
                //catches up. Resetting here rather than at the bottom is what makes that safe:
                //anything signalled after this point is still pending when the loop comes back
                //around, and every signal is sent after the state it is announcing.
                taskAvailable.Reset();

                if (dispatcherShutdown.IsCancellationRequested)
                {
                    break;
                }

                bool peekSuccessful = processingTasks.TryPeek(out CancellableWorkerTask<byte[]>? firstTask);
                bool handledATask = false;

                //An aborted task can still be sitting at the head of the queue. Drop it rather than
                //speaking it - and rather than skipping straight back to the top of the loop, which
                //used to spin a core because it also skipped the stand-down block at the bottom.
                if (peekSuccessful && firstTask.CancellationTokenSource.IsCancellationRequested)
                {
                    processingTasks.TryDequeue(out CancellableWorkerTask<byte[]>? abortedTask);
                    handledATask = true;
                }
                else if (peekSuccessful && firstTask.IsWorkComplete)
                {
                    logger.LogInformation($"Speak call starting to speak. Presently there are {processingTasks.Count} speech processing tasks in the queue.");
                    IsSpeaking = true;

                    byte outputSpeechAttempts = 0;
                    for (; outputSpeechAttempts < 3; outputSpeechAttempts++)
                    {
                        try
                        {

                            await speechAudioPlayer.PlayAsync(firstTask.WorkOutput, firstTask.CancellationTokenSource.Token);
                            break;
                        }
                        catch (Exception ex)
                        {
                            logger.LogError($"Failed to output speech {outputSpeechAttempts + 1} times.");
                        }
                    }

                    if (outputSpeechAttempts == 3)
                    {
                        logger.LogError("Gave up on trying to output speech. Moving on.");
                    }

                    logger.LogInformation($"Dequeueing task while there are {processingTasks.Count} speech processing tasks in the queue.");

                    processingTasks.TryDequeue(out firstTask);
                    handledATask = true;

                    lock (isSpeakingLocker)
                    {
                        if (processingTasks.IsEmpty)
                        {
                            DoneSpeaking();
                        }
                    }
                }

                lock (isSpeakingLocker)
                {
                    if (processingTasks.IsEmpty)
                    {
                        IsSpeaking = false;
                    }
                }

                //Something was taken off the queue and there is more behind it, so come straight
                //back round. Needed because the reset at the top can consume the signal that
                //belonged to the next item, which would otherwise strand a ready one at the head.
                //This is one signal per item handled, not a spin - when the head is not ready,
                //nothing is signalled and the loop blocks.
                if (handledATask && !processingTasks.IsEmpty)
                {
                    taskAvailable.Set();
                }

            }

            logger.LogInformation("TTS dispatch loop exited.");
        }


        private void ProcessTextForSpeech(string textToSpeak, CancellableWorkerTask<byte[]> cancellableTask)
        {
            logger.LogInformation($"Speak call beginning to process: {SummarizeTextToSpeak(textToSpeak)}");

            if (cancellableTask.CancellationTokenSource.Token.IsCancellationRequested)
            {
                logger.LogInformation("Speech abort requested; aborting speech from OpenAI TTS.");
                return;
            }

            try
            {
                cancellableTask.WorkOutput = speechAudioGenerator.GenerateSpeech(textToSpeak);
            }
            catch (Exception ex)
            {
                //Cancelling its own token is what makes the dispatch loop drop this one. Without
                //that it stays at the head of the queue with IsWorkComplete never set, and every
                //later Speak call queues up behind it and is never heard.
                logger.LogError(ex, $"Failed to generate speech for \"{SummarizeTextToSpeak(textToSpeak)}\"; dropping it so later speech still plays.");
                cancellableTask.CancellationTokenSource.Cancel();
                taskAvailable.Set();

                return;
            }

            logger.LogInformation("Speech mp3 data received. Will play when playing is available..");


            if (cancellableTask.CancellationTokenSource.Token.IsCancellationRequested)
            {
                logger.LogInformation("Speech abort requested; aborting speech from OpenAI TTS.");
                return;
            }

            //Processing is now done
            cancellableTask.IsWorkComplete = true;
            taskAvailable.Set();
        }
    }
}
