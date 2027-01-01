using System.Threading.Tasks;

namespace StarmaidIntegrationComputer.Thalassa.VoiceToText
{
    /// <summary>
    /// Listens for spoken input and turns it into text, and controls when that listening stops.
    /// </summary>
    /// <remarks>
    /// Depending on this rather than on <see cref="VoiceToTextManager"/> also lets ThalassaCore be
    /// constructed in a test, without a real microphone listener or the transcription service
    /// behind it.
    /// </remarks>
    public interface IVoiceToTextManager
    {
        Task<string> StartListeningAndInterpret(string context = "");

        void CancelCurrentListening();

        void ConcludeCurrentListening();
    }
}
