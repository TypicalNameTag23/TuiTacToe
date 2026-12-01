using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Common;
using Common.Coding.Decoding;
using Common.Decoding;
using Common.Encoding;
using Common.Packets;
using Common.Packets.Generic;
using Common.Packets.Handshake;

namespace Client;

public class ServerConnectionHandler : IDisposable
{
     private readonly IPAddress _address;
     private readonly ushort _port;
     private readonly X509Certificate2 _cert;
     private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(5);
     
     private CancellationTokenSource? _cancellationTokenSource;
     private PacketHandler? _packetProcessor;
     private TcpClient? _server;

     public EventHandler<EventArgs>? OnConnectionClosed;
     public EventHandler<AbstractPacket>? OnPacketReceived;
     private readonly PacketEncoder _encoder;
     private readonly PacketDecoder _decoder;
     private SslStream? _ssl;
     public bool Connected => _server != null;

     public ServerConnectionHandler(IPAddress address, ushort port, X509Certificate2 cert)
     {
          _address = address;
          _port = port;
          _cert = cert;
          _encoder = PacketEncoderFactory
               .New()
               .WithDefaultEncoders()
               .Create();

          _decoder = PacketDecoderFactory
               .New()
               .WithDefaultDecoders()
               .WithDefaultPackets()
               .Create();
     }
     
     public async Task<bool> TryConnectAsync(CancellationTokenSource cancellationTokenSource)
     {
          _cancellationTokenSource = cancellationTokenSource;
          // make sure we aren't already connected
          if (Connected)
          {
               return true;
          }

          try
          {
               // try connecting to the server
               _server = new TcpClient();
               await _server.ConnectAsync(_address, _port);
               // try encrypting the stream
               _ssl = new SslStream(_server.GetStream());
               await _ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
               {
                    // verify that the certificate matches the expected cert
                    RemoteCertificateValidationCallback = (_, certificate, _, _) => certificate?.GetCertHashString() == _cert.Thumbprint
               });

               // create a new packet processor to process incoming data from the stream
               _packetProcessor = new PacketHandler(_ssl, _encoder, _decoder, TimeSpan.FromSeconds(5));
               // tell packet processor what to do when it decodes a packet
               _packetProcessor.OnPacketReceived += (s, p) =>
               {
                    if (p is CloseConnectionPacket)
                    {
                         CloseConnectionAsync().Wait();
                         return;
                    }
                    
                    OnPacketReceived?.Invoke(s, p);
               };
               // start the processor and allow it to run in the background
               // pass the cancellation token to allow for canceling the task if need be
               _ = _packetProcessor.StartAsync(cancellationTokenSource.Token);

               // try to send an open connection packet
               var openConnectionPacket = new OpenConnectionPacket();
               var response = await TrySendAndGetResponseAsync(openConnectionPacket);
               if (response is not { PacketType: PacketType.Accepted })
               {
                    Console.WriteLine("Failed to connect to the backend server, server responded with non Accepted packet!");

                    await CloseConnectionAsync();
                    return false;
               }

               // we are connected, start sending heartbeats
               _ = StartHeartbeatTask();
          }
          catch (SocketException e)
          {
               Console.WriteLine("Failed to connect to the backend server, is it up?");
               Console.WriteLine(e);

               await CloseConnectionAsync();
               return false;
          }
          catch (AuthenticationException e)
          {
               Console.WriteLine("Failed to verify the backend server's identity!");
               Console.WriteLine(e);
               
               await CloseConnectionAsync();
               return false;
          }
          
          return true;
     }

     public async Task DisconnectAsync()
     {
          // if we arent connected do nothing
          if (!Connected)
          {
               return;
          }

          // try to notify the server that we are closing the connection 
          await TrySendAsync(new CloseConnectionPacket());
          await CloseConnectionAsync();
     }

     public async Task<bool> TrySendAsync(AbstractPacket packet)
     {
          // dont try sending packets if we know we are not connected
          if (!Connected)
          {
               return false;
          }
          
          try
          {
               // try to send a packet
               await _packetProcessor!.TrySendAsync(packet);
          }
          catch (Exception e)
          {
               // if an exception is thrown, the server is likely down
               Console.WriteLine("Failed to send packet");
               Console.WriteLine(e);
               
               // close the connection
               await CloseConnectionAsync();
               return false;
          }
          
          return true;
     }

     public async Task<AbstractResponsePacket?> TrySendAndGetResponseAsync(AbstractRespondablePacket packet)
     {
          // dont try sending packets if we know we are not connected
          if (!Connected)
          {
               return null;
          }
          
          try
          {
               // try to send a packet
               return await _packetProcessor!.TrySendAndGetResponseAsync(packet);
          }
          catch (Exception e)
          {
               // if an exception is thrown, the server is likely down
               Console.WriteLine("Failed to send packet");
               Console.WriteLine(e);
               
               // close the connection
               await CloseConnectionAsync();
               return null;
          }
     }

     private Task StartHeartbeatTask()
     {
          // run task on new thread
          return Task.Run(async () =>
          {
               // while not canceled, keep sending heartbeats
               while (_cancellationTokenSource is { IsCancellationRequested: false })
               {
                    var packet = new HeartbeatPacket();
                    var response = await TrySendAndGetResponseAsync(packet);
                    if (response is not { PacketType: PacketType.Accepted })
                    {
                         Console.WriteLine("Didn't receive heartbeat response from server, disconnecting.");
                         await CloseConnectionAsync();
                         break;
                    }
                    
                    await Task.Delay(HeartbeatInterval);
               }
          });
     }

     private async Task CloseConnectionAsync()
     {
          // dont do anything if already disconnected
          if (!Connected)
          {
               return;
          }
          
          // cancel all tasks that have been fired off (heartbeat, packet processor)
          await _cancellationTokenSource!.CancelAsync();
          
          // close connection to server and free resources
          if (_ssl != null)
          {
               _ssl.Close();
               await _ssl.DisposeAsync();
          }
          
          _server!.Close();
          _server.Dispose();
          Console.WriteLine("Connection closed");
          _server = null;
          
          // notify listeners that the connection has been closed
          OnConnectionClosed?.Invoke(this, EventArgs.Empty);
     }

     public void Dispose()
     {
          _cancellationTokenSource?.Dispose();
          _server?.Dispose();
          _ssl.Dispose();
     }
}