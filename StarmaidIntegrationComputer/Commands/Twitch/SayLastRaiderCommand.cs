using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Logging;

using StarmaidIntegrationComputer.Common.DataStructures.Audience;
using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;
using StarmaidIntegrationComputer.Twitch.ExternalApiClients.Pronouns;

namespace StarmaidIntegrationComputer.Commands.Twitch
{
    internal class SayLastRaiderCommand : CommandBase
    {
        public AudienceRegistry AudienceRegistry { get; }
        private readonly PronounLookupService pronounLookupService;

        public SayLastRaiderCommand(ILogger<CommandBase> logger, ISpeechComputer speechComputer, AudienceRegistry audienceRegistry, PronounLookupService pronounLookupService) : base(logger, speechComputer)
        {
            AudienceRegistry = audienceRegistry;
            this.pronounLookupService = pronounLookupService;
        }

        protected override async Task PerformCommandAsync(CancellationToken abortToken)
        {
            if (!AudienceRegistry.Raiders.Any())
            {
                speechComputer.Speak($"No raiders found.");
                return;
            }

            RaiderInfo raiderInfo = AudienceRegistry.Raiders.First();
            string lastShoutedOutDescription = "Not shouted out.";
            if (raiderInfo.LastShoutedOut != null)
            {
                int minutesAgo = (DateTime.Now - raiderInfo.LastShoutedOut).Value.Minutes;
                lastShoutedOutDescription = $"Last shouted out {minutesAgo} minutes ago.";
            }

            string raiderDisplay = await pronounLookupService.GetPronounLabelOrEmptyString(raiderInfo.RaiderName);

            //Last chance to stop - an abort after this point cannot unsay it.
            abortToken.ThrowIfCancellationRequested();
            speechComputer.Speak($"Last raider: {raiderDisplay} at {raiderInfo.RaidTime.ToString("hh mm tt")}.  {lastShoutedOutDescription}");
        }
    }
}
