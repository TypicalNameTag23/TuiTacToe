using Common;
using Common.Packets;
using Common.Packets.Game;
using Common.Packets.Generic;
using Common.Packets.Lobby;

namespace Client;

public class GameSessionManager
{
    private readonly ServerConnectionHandler _connectionHandler;

    public bool InGame { get; private set; }
    public int? LobbyCode { get;  private set; }
    public string? OpponentUsername { get; private set; }
    public PlayerType PlayerType { get; private set; }

    public EventHandler<string>? OnOpponentJoin;
    public EventHandler<EventArgs>? OnOpponentDisconnect;
    public EventHandler<(short, short)>? OnBoardUpdateReceived;
    public EventHandler<bool>? OnGameCompleted;

    public GameSessionManager(ServerConnectionHandler connectionHandler)
    {
        _connectionHandler = connectionHandler;
        _connectionHandler.OnConnectionClosed += OnConnectionClosed;
        connectionHandler.OnPacketReceived += OnPacketReceived;
    }

    private void OnConnectionClosed(object? sender, EventArgs e)
    {
        InGame = false;
        LobbyCode = null;
        OpponentUsername = null;
    }

    public async Task<bool> TryCreateGameLobby()
    {
        // dont create a new lobby if we know we are in a game
        if (InGame)
        {
            return false;
        }
        
        // try sending create lobby packet
        var packet = new CreateLobbyPacket();
        var response = await _connectionHandler.TrySendAndGetResponseAsync(packet);
        if (response is not LobbyCreationInformationPacket lobbyCreationInfo)
        {
            // if the server doesnt respond with the creation info something went wrong
            return false;
        }

        // extract the information for our current game session
        LobbyCode = lobbyCreationInfo.LobbyId;
        PlayerType = PlayerType.X;
        InGame = true;
        
        return true;
    }

    public async Task<bool> TryJoinLobby(int code)
    {
        // dont allow user to join a lobby if they are already in a game
        if (InGame)
        {
            return false;
        }
        
        // try sending a join lobby packet
        var packet = new JoinLobbyPacket(code);
        var response = await _connectionHandler.TrySendAndGetResponseAsync(packet);
        if (response is not LobbyJoinInformationPacket lobbyJoinInfo)
        {
            // if we dont get the lobby info something was wrong 
            return false;
        }

        // extract the current game session info
        OpponentUsername = lobbyJoinInfo.OpponentUsername;
        PlayerType = PlayerType.O;
        InGame = true;
        
        return true;
    }

    public async Task<bool> TryLeaveGameLobby()
    {
        // cant leave a game if we are not in one
        if (!InGame)
        {
            return false;
        }
        
        // try sending request to leave game to server
        var packet = new LeaveLobbyPacket();
        var response = await _connectionHandler.TrySendAndGetResponseAsync(packet);
        if (response is not { PacketType: PacketType.Accepted })
        {
            // we are still in the game
            return false;
        }
        
        // update game session info to reflect that we are no longer in an active session
        InGame = false;
        LobbyCode = null;
        OpponentUsername = null;
        
        return true;
    }

    public async Task<bool> TryPlayingPosition(short x, short y)
    {
        // not in game, no position to play
        if (!InGame)
        {
            return false;
        }

        // try sending a request to play a position and wait for response
        var packet = new BoardPlayedPacket(x, y);
        var response = await _connectionHandler.TrySendAndGetResponseAsync(packet);
        return response is { PacketType: PacketType.Accepted };
    }

    private void OnPacketReceived(object? sender, AbstractPacket packet)
    {
        // packets that can be sent by the server anytime when another use does something
        switch (packet.PacketType)
        {
            case PacketType.OpponentConnected:
            {
                var opponentConnectedPacket = (OpponentConnectedPacket) packet;
                OpponentUsername = opponentConnectedPacket.Username;
                OnOpponentJoin?.Invoke(this, opponentConnectedPacket.Username);
                
                break;
            }
            case PacketType.OpponentDisconnected:
            {
                OnOpponentDisconnect?.Invoke(this, EventArgs.Empty);
                
                break;
            }
            case PacketType.UpdateBoard:
            {
                var updateBoardPacket = (UpdateBoardPacket) packet;
                OnBoardUpdateReceived?.Invoke(this, (updateBoardPacket.X, updateBoardPacket.Y));
                
                break;
            }
            case PacketType.GameCompleted:
            {
                var gameCompletedPacket = (GameCompletedPacket) packet;
                OnGameCompleted?.Invoke(this, gameCompletedPacket.WinnerUsername != null && gameCompletedPacket.WinnerUsername != OpponentUsername);
                InGame = false;
                LobbyCode = null;
                OpponentUsername = null;
                
                break;
            }
        }
    }
}