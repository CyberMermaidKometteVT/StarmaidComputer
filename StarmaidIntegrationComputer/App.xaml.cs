using System;
using System.Threading;
using System.Windows;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;

namespace StarmaidIntegrationComputer
{

    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        private ServiceProvider serviceProvider;
        private readonly ILogger<App> logger;

        public App()
        {
            //TODO: Link to better builder inc. settings: https://thecodeblogger.com/2021/05/04/how-to-use-appsettings-json-config-file-with-net-console-applications/ 

            Startup startup = new Startup();

            serviceProvider = startup.ConfigureServices();
            logger = serviceProvider.GetService<ILogger<App>>();
        }
        private void OnStartup(object sender, StartupEventArgs a)
        {
            try
            {
                var mainWindow = serviceProvider.GetRequiredService<IntegrationComputerMainWindow>();
                mainWindow.Show();

                Application.Current.DispatcherUnhandledException += Current_DispatcherUnhandledException;
            }
            catch (Exception ex)
            {
                HandleTopLevelException(ex);
            }
        }

        private void OnExit(object sender, ExitEventArgs e)
        {
            logger.LogInformation("Integration Computer shutting down; disposing services.");

            try
            {
                //Disposing the provider is what gives disposable singletons - the TTS
                //dispatcher's background loop, for one - the chance to shut down. Until this was
                //added they were simply abandoned when the process ended.
                serviceProvider.Dispose();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Something threw while disposing services during shutdown.");
            }
        }

        private void Current_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            HandleTopLevelException(e.Exception);
        }

        private void HandleTopLevelException(Exception ex)
        {
            logger.LogCritical($"UNHANDLED EXCEPTION: {ex.Message}{Environment.NewLine}{ex.StackTrace}");

            Exception? lastException = ex.InnerException;
            while (lastException != null)
            {
                logger.LogCritical($"Inner exception: {ex.Message}{Environment.NewLine}{ex.StackTrace}");
                lastException = lastException.InnerException;
            }

            var speechComputer = serviceProvider.GetService<ISpeechComputer>();
            speechComputer.SpeechCompleted += () => throw ex;
            speechComputer.Speak($"The Integration Computer, which runs the AI, just crashed. It's a {ex.GetType()}, see the log for more details.");
            while (speechComputer.IsSpeaking)
            {
                Thread.Sleep(1000);
            }

        }
    }
}
