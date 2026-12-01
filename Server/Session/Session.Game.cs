using Common.Packets.Game;
using Common.Packets.Generic;
using Common.Packets.Lobby;

namespace Server;

public partial class Session
{
    private readonly Func<int, GameSession?> _getGameSession;
    private readonly Func<Session, GameSession> _createGameSession;
    
    public GameSession? GameSession { get; private set; }

    private async Task HandleBoardPlayedAsync(BoardPlayedPacket packet)
    {
        // only allow if the client is authenticated, in game, and can play at the position
        if (!Authenticated || GameSession is null || !GameSession.PlayPosition(this, packet.X, packet.Y))
        {
            await _packetHandler.TrySendAsync(new DeniedPacket(packet.Id));
            return;
        }
          
        await _packetHandler.TrySendAsync(new AcceptedPacket(packet.Id));
    }

    private async Task JoinLobbyAsync(JoinLobbyPacket packet)
    {
        // only allow if the client is authenticated, and not in a game
        if (!Authenticated || GameSession != null)
        {
            await _packetHandler.TrySendAsync(new DeniedPacket(packet.Id));
            return;
        }
          
        // try getting the game session
        GameSession = _getGameSession(packet.LobbyId);
        
        // if there is no game session
        if (GameSession == null)
        {
            // deny
            await _packetHandler.TrySendAsync(new DeniedPacket(packet.Id));
            return;
        }

        // otherwise connect to this game session and start listening for events from this session
        GameSession.Connect(this);
        GameSession.OnGameCompleted += OnGameCompletedAsync; 
        GameSession.OnOpponentDisconnected += OnOpponentDisconnectedAsync; 
        GameSession.OnBoardUpdated += OnBoardUpdatedAsync;

        // let client know of their new game session
        var responsePacket = new LobbyJoinInformationPacket(GameSession.Host!.User!.Username, packet.Id);
        await _packetHandler.TrySendAsync(responsePacket);
    }

    private async Task HandleLeaveLobbyPacketAsync(uint id)
    {
        // only allow if the client is authenticated, and in a game
        if (!Authenticated || GameSession == null)
        {
            await _packetHandler.TrySendAsync(new DeniedPacket(id));
            return;
        }
          
        // stop listening to events from this session
        GameSession.OnGameCompleted -= OnGameCompletedAsync; 
        GameSession.OnGuestConnected -= OnOpponentConnectedAsync; 
        GameSession.OnOpponentDisconnected -= OnOpponentDisconnectedAsync; 
        
        // leave
        GameSession.Disconnect(this);
        GameSession = null;
        
        // let client know their request was accepted
        await _packetHandler.TrySendAsync(new AcceptedPacket(id));
    }

    private async Task CreateLobbyAsync(uint id)
    { 
        // only allow if the client is authenticated, and not in a game
        if (!Authenticated || GameSession != null)
        {
            await _packetHandler.TrySendAsync(new DeniedPacket(id));
            return;
        }
                    
        // get server to create a game session and subscribe to its events
        GameSession = _createGameSession(this);
        GameSession.OnGameCompleted += OnGameCompletedAsync; 
        GameSession.OnGuestConnected += OnOpponentConnectedAsync; 
        GameSession.OnOpponentDisconnected += OnOpponentDisconnectedAsync; 
        GameSession.OnBoardUpdated += OnBoardUpdatedAsync;

        // give client game session info
        var packet = new LobbyCreationInformationPacket(GameSession.LobbyId, id);
        await _packetHandler.TrySendAsync(packet);
    }

    private async void OnBoardUpdatedAsync(object? sender, (Session, short, short) e)
    {
        // if the session updating the board is this one we dont need to notify it of board updates
        if (e.Item1 == this)
        {
            return;
        }

        // notify the session that the board has been updated
        await _packetHandler.TrySendAsync(new UpdateBoardPacket(e.Item2, e.Item3));
    }

    private async void OnOpponentConnectedAsync(object? sender, Session session)
    {
        // let client know somebody has joined their lobby
        await _packetHandler.TrySendAsync(new OpponentConnectedPacket(session.User!.Username));
    }

    private async void OnOpponentDisconnectedAsync(object? sender, EventArgs e)
    { 
        // let client know their opponent has left
        await _packetHandler.TrySendAsync(new OpponentDisconnectedPacket());
    }

    private async void OnGameCompletedAsync(object? sender, Session? winner)
    {
        // let client know that the game is complete
        await _packetHandler.TrySendAsync(new GameCompletedPacket(winner?.User?.Username));
        
        // if the winner is this session
        if (winner == this)
        {
            // add a win
            User!.Wins += 1;
            // and update the user information in the db
            await _tryUpdateUserAsync(User);
        }
          
        // remove the user from an active game session
        GameSession?.OnGameCompleted -= OnGameCompletedAsync; 
        GameSession?.OnGuestConnected -= OnOpponentConnectedAsync; 
        GameSession?.OnOpponentDisconnected -= OnOpponentDisconnectedAsync; 
        GameSession = null;
    }
}