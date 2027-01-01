using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

using Microsoft.Extensions.Logging;

using StarmaidIntegrationComputer.StarmaidSettings;
using StarmaidIntegrationComputer.Thalassa.SpeechSynthesis;

namespace StarmaidIntegrationComputer.UdpThalassaControl
{
    public class UdpCommandListener : IDisposable
    {
        private bool isRunning = false;
        public int? RunningPortNumber { get; private set; } = null;

        private readonly UdpCommandSettings settings;
        private readonly ISpeechComputer speechComputer;
        private readonly RemoteThalassaControlInterpreter remoteThalassaControlInterpreter;
        private readonly ILogger<UdpCommandListener> logger;

        private Socket? socket;
        private EndPoint? remoteEndPoint;

        private const int BUFFER_LENGTH = 100;


        private List<IDisposable> disposables { get; } = new List<IDisposable>();

        public UdpCommandListener(UdpCommandSettings settings, ILoggerFactory loggerFactory, ISpeechComputer speechComputer, RemoteThalassaControlInterpreter remoteThalassaControlInterpreter)
        {
            this.settings = settings;
            this.speechComputer = speechComputer;
            this.remoteThalassaControlInterpreter = remoteThalassaControlInterpreter;
            this.logger = loggerFactory.CreateLogger<UdpCommandListener>();
        }

        public void Start()
        {
            if (isRunning)
            {
                return;
            }

            isRunning = true;

            socket = new Socket(SocketType.Dgram, ProtocolType.Udp);

            disposables.Add(socket);

            var ipBytes = settings.IpAddress
                .TrimStart("htps:/".ToCharArray())
                .Split(".")
                .Select(octet =>
                {
                    byte result;
                    if (!byte.TryParse(octet, out result))
                    {
                        throw new InvalidOperationException("Invalid IP address in the General Settings UDP Listener config - it should be in the format xxx.xxx.xxx.xxx");
                    }
                    return result;
                });


            try
            {
                socket.Bind(new IPEndPoint(new IPAddress(ipBytes.ToArray()), 0));
                RunningPortNumber = (socket.LocalEndPoint as IPEndPoint).Port;

                byte[] buffer = new byte[BUFFER_LENGTH];

                remoteEndPoint = new IPEndPoint(IPAddress.Any, 0);
                StartListening(buffer);
                WritePortNumber();
            }
            catch (Exception ex)
            {
                string errorMessage = $"Error starting UDP command listener: {ex.Message}";
                speechComputer.Speak("Error starting UDP command listener. See log for details.");
                logger.LogError(ex, errorMessage);
                Stop(); // Intentionally not bothering to await this
            }
        }

        public async Task Stop()
        {
            if (!isRunning)
            {
                return;
            }

            RunningPortNumber = null;
            WritePortNumber();

            await socket.DisconnectAsync(false);
            socket.Close();
            socket.Dispose();
            disposables.Remove(socket);

            isRunning = false;
        }

        private void WritePortNumber()
        {
            File.WriteAllText(settings.OutputPortFilePath, RunningPortNumber?.ToString());
        }

        private EndPoint StartListening(byte[] buffer)
        {
            try
            {
                socket.BeginReceiveFrom(buffer, 0, buffer.Length, SocketFlags.None, ref remoteEndPoint, OnDataReceived_InterpretCommand, buffer);
                logger.LogInformation($"Starting to listen on UDP {RunningPortNumber?.ToString()}");
            }
            catch (ObjectDisposedException)
            {
                //Shutdown raced us between the isRunning check and here. Expected during exit.
                logger.LogInformation("UDP listener socket was closed; no longer listening.");
            }

            return remoteEndPoint;
        }


        private void OnDataReceived_InterpretCommand(IAsyncResult result)
        {
            if (!isRunning)
            {
                //Disposing the socket completes any pending receive, which lands here. There is
                //no command to read and nothing to listen for any more.
                return;
            }

            byte[]? buffer = result.AsyncState as byte[];
            if (buffer == null || buffer.Length == 0)
            {
                string warningMessage = "Warning: UDP packet received, but no command was included. This means something is misconfigured!";
                speechComputer.Speak(warningMessage);
                logger.LogWarning(warningMessage);
            }
            else
            {
                string? message = Encoding.UTF8.GetString(buffer);
                if (message != null)
                {
                    message = message.Trim('\0').Trim().ToUpper();
                    logger.LogInformation($"Received UDP command: {message}");
                    remoteThalassaControlInterpreter.Interpret(message);
                    buffer = new byte[BUFFER_LENGTH];
                }
                else
                {
                    logger.LogInformation($"Received empty UDP command");
                }
                StartListening(buffer);
            }
        }

        public void Dispose()
        {
            //Cleared before the socket is disposed, so a receive callback that is already in
            //flight knows not to re-arm against a socket that is about to go away.
            isRunning = false;

            foreach (IDisposable disposable in disposables)
            {
                disposable.Dispose();
            }
        }
    }
}
