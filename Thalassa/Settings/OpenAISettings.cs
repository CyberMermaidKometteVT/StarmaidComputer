namespace StarmaidIntegrationComputer.Thalassa.Settings
{
    public class OpenAISettings
    {
        public string Model { get; set; } = "gpt-4.1-mini";
        public string GptChatPrompt { get; set; }
        public string GptCommandPrompt { get; set; }
        public string[] CommandPrefixPhrases { get; set; }

        /// <summary>
        /// Reasoning effort sent to the model. Leave null to omit it.
        /// With function tools on (Chat Completions, as of 2026-12-31):
        /// <list type="bullet">
        ///   <item><description>gpt-4o-mini, other non-reasoning models: omit (null, not "")</description></item>
        ///   <item><description>GPT-5.4 to 5.6, GPT-6 Sol, GPT-6 Luna: "none"</description></item>
        ///   <item><description>GPT-6 Astra, GPT-6.1 Sol: unsupported; tools need the Responses API</description></item>
        /// </list>
        /// </summary>
        public string? ReasoningEffort { get; set; } = null;
    }
}
