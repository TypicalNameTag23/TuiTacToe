using Common;
using Common.Coding.Decoding;
using Common.Decoding;
using Common.Encoding;
using Common.Packets;
using Common.Packets.Game;
using Common.Packets.Generic;
using Common.Packets.Handshake;
using Common.Packets.Leaderboard;
using Common.Packets.Lobby;
using Server.Data;
using Server.Data.Models;

namespace Server;

public partial class Session : IDisposable
{
     private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(10);
     private static readonly TimeSpan HeartbeatCheckInterval = TimeSpan.FromSeconds(5);
     
     private readonly ILeaderboardSource _leaderboardSource;
     
     private CancellationTokenSource _cancellationTokenSource;
     private PacketHandler _packetHandler;
     private DateTime _lastHeartbeat;
     private Stream? _clientStream;
     private readonly PacketEncoder _encoder;
     private readonly PacketDecoder _decoder;

     public EventHandler<EventArgs>? OnDisconnect { get; set; }

     public Session(
          Stream clientStream, 
          ILeaderboardSource leaderboardSource,
          Func<Session, GameSession> createGameSession,
          Func<int, GameSession?> getGameSession,
          Func<string, string, Task<User?>> tryCreateUserAsync,
          Func<User, Task<bool>> tryUpdateUserAsync,
          Func<string, string, Task<User?>> validatePasswordAsync)
     {
          _clientStream = clientStream;
          _leaderboardSource = leaderboardSource;
          _createGameSession = createGameSession;
          _getGameSession = getGameSession;
          _tryCreateUserAsync = tryCreateUserAsync;
          _tryUpdateUserAsync = tryUpdateUserAsync;
          _validatePasswordAsync = validatePasswordAsync;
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

     public async Task StartAsync()
     {
          _cancellationTokenSource = new CancellationTokenSource();
          _packetHandler = new PacketHandler(_clientStream!, _encoder, _decoder, TimeSpan.FromSeconds(5));
          _packetHandler.OnPacketReceived += (_, packet) => OnPacketReceivedAsync(packet);
          _lastHeartbeat = DateTime.UtcNow;
          
          var packetHandlerTask = _packetHandler.StartAsync(_cancellationTokenSource.Token);
          var heartbeatTask = StartHeartbeatTask();
          await Task.WhenAll(packetHandlerTask, heartbeatTask);
     }

     private Task StartHeartbeatTask()
     {
          return Task.Run(async () =>
          {
               while (!_cancellationTokenSource.IsCancellationRequested)
               {
                    await Task.Delay(HeartbeatCheckInterval, _cancellationTokenSource.Token);
                    if (DateTime.UtcNow - _lastHeartbeat >= HeartbeatInterval)
                    {
                         Console.WriteLine($"{(DateTime.UtcNow - _lastHeartbeat).Seconds} seconds since last heartbeat, disconnecting.");
                         await DisconnectAsync();
                    }
               }
          });
     }

     public async Task DisconnectAsync()
     {
          // remove listeners for game session so that they dont get called when we disconnect the client
          GameSession?.OnGameCompleted -= OnGameCompletedAsync;
          GameSession?.OnGuestConnected -= OnOpponentConnectedAsync;
          GameSession?.OnOpponentDisconnected -= OnOpponentDisconnectedAsync;
          GameSession?.OnBoardUpdated -= OnBoardUpdatedAsync;
          GameSession?.Disconnect(this);
          GameSession = null;
          
          // try telling the client that they are being disconnected
          await _packetHandler.TrySendAsync(new CloseConnectionPacket());
          _clientStream?.Close();
          _clientStream = null;

          // cancel long running tasks (heartbeat, packet processor)
          await _cancellationTokenSource.CancelAsync();
          OnDisconnect?.Invoke(this, EventArgs.Empty);
     }

     public void Dispose()
     {
          _cancellationTokenSource.Dispose();
          _clientStream?.Dispose();
     }

     private async Task OnPacketReceivedAsync(AbstractPacket packet)
     {
          switch (packet.PacketType)
          {
               case PacketType.OpenConnection:
               {
                    var p = (AbstractRespondablePacket)packet;
                    await _packetHandler.TrySendAsync(new AcceptedPacket(p.Id));
                    break;
               }
               case PacketType.Register:
               {
                    await RegisterAsync((RegisterPacket) packet);
                    break;
               }
               case PacketType.Login:
               {
                    await LoginAsync((LoginPacket) packet);
                    break;
               }
               case PacketType.CreateLobby:
               {
                    var p = (AbstractRespondablePacket)packet;
                    await CreateLobbyAsync(p.Id);
                    break;
               }
               case PacketType.LeaveLobby:
               {
                    var p = (AbstractRespondablePacket)packet;
                    await HandleLeaveLobbyPacketAsync(p.Id);
                    break;
               }
               case PacketType.JoinLobby:
               {
                    await JoinLobbyAsync((JoinLobbyPacket) packet);
                    break;
               }
               case PacketType.Heartbeat:
               {
                    _lastHeartbeat = DateTime.UtcNow;
                    var p = (AbstractRespondablePacket)packet;
                    await _packetHandler.TrySendAsync(new AcceptedPacket(p.Id));
                    break;
               }
               case PacketType.CloseConnection:
               {
                    Console.WriteLine($"SshServer disconnected.");
                    await DisconnectAsync();
                    break;
               }
               case PacketType.BoardPlayed:
               {
                    await HandleBoardPlayedAsync((BoardPlayedPacket) packet);
                    break;
               }
               case PacketType.ViewLeaderboard:
               {
                    var leaderboard = await _leaderboardSource.GetLeaderboardAsync();
                    var first = leaderboard.Count >= 1 ? leaderboard[0] : null;
                    var second = leaderboard.Count >= 2 ? leaderboard[1] : null;
                    var third = leaderboard.Count == 3 ? leaderboard[2] : null;
                    
                    await _packetHandler.TrySendAsync(new LeaderboardInformationPacket(((AbstractRespondablePacket)packet).Id, first, second, third));
                    break;
               }
               default:
               {
                    Console.WriteLine($"Received server side packet from client");
                    if (packet is AbstractRespondablePacket p)
                    {
                         await _packetHandler.TrySendAsync(new DeniedPacket(p.Id));
                    }
                    
                    break;
               }
          }
     }
}