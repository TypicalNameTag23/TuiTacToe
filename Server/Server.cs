using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Common.Utilities;
using Server.Data;
using Server.Data.Models;

namespace Server;

/// <summary>
/// The backend server
/// </summary>
/// <param name="port">The port the server runs on</param>
/// <param name="certificate">The certificate to use for TLS encryption, null if TLS should be disabled</param>
/// <param name="userRepository">The user repository</param>
/// <param name="leaderboardSource">The leaderboard source</param>
public class Server(
    int port, 
    X509Certificate2? certificate, 
    IUserRepository userRepository, 
    ILeaderboardSource leaderboardSource) : IDisposable
{
    private const int PollTimeoutMillis = 10;

    private TcpListener _listener;
    private readonly List<Session> _sessions = [];
    private readonly Dictionary<int, GameSession> _gameSessionMap = [];

    private readonly Random _random = new();

    public bool Running { get; private set; }

    public void Start()
    {
        Running = true;
        // start listening for new tcp connections
        _listener = new TcpListener(IPAddress.Any, port);
        _listener.Start();
        Console.WriteLine($"Server running and listening on port {port}...");

        while (Running)
        {
            Poll();
            // dont exhaust thread
            Thread.Sleep(PollTimeoutMillis);
        }
    }

    public async Task StopAsync()
    {
        _listener.Stop();
        Running = false;
        
        foreach (var session in _sessions)
        {
            // dont notify us of disconnects
            session.OnDisconnect -= OnSessionDisconnected;
            // disconnect client
            await session.DisconnectAsync();
            session.Dispose();
        }
    }

    private void Poll()
    {
        // accept new connections
        while (_listener.Pending())
        {
            try
            {
                var client = _listener.AcceptTcpClient();
                Stream stream = client.GetStream();

                // here mainly for testing purposes where it is easier to just not find a cert
                if (certificate != null)
                {
                    var ssl = new SslStream(client.GetStream());

                    try
                    {
                        // authenticate ssl stream
                        ssl.AuthenticateAsServer(certificate);
                        Console.WriteLine($"Server: {ssl.SslProtocol}, {ssl.NegotiatedCipherSuite}");
                        stream = ssl;
                    }
                    catch (AuthenticationException e)
                    {
                        Console.WriteLine("Failed to authenticate with client:");
                        Console.WriteLine(e.Message);
                        continue;
                    }
                }

                var session = new Session(
                    stream,
                    leaderboardSource,
                    CreateGameSession,
                    GetGameSession,
                    TryCreateUserAsync,
                    TryUpdateUserAsync,
                    ValidatePasswordAsync);
                session.OnDisconnect += OnSessionDisconnected;
                _ = session.StartAsync();

                _sessions.Add(session);
                Console.WriteLine($"SshServer {client.Client.RemoteEndPoint} connected");
            }
            catch (IOException e)
            {
                Console.WriteLine("Failed to connect to client:");
                Console.WriteLine(e);
            }
        }
    }

    private GameSession? GetGameSession(int lobbyId)
    {
        // try and get the game session being requested, make sure that there isn't already a guest in the lobby
        if (!_gameSessionMap.TryGetValue(lobbyId, out var gameSession) || gameSession.Guest != null)
        {
            return null;
        }
        
        return gameSession;
    }

    private async Task<User?> ValidatePasswordAsync(string username, string password)
    {
        try
        {
            // get the user
            var user = await userRepository.GetUserAsync(username);
            if (user == null)
            {
                // if they dont exist return nothing
                return null;
            }
            
            // otherwise hash the provided password with the user's salt
            var hashedPassword = HashHelper.HashPassword(password, user.Salt);
            // use this to prevent timing attacks
            var passwordsMatch = CryptographicOperations.FixedTimeEquals(hashedPassword,user.PasswordHash);
            // if the hashes match, return the user to signify a valid password, otherwise null
            return passwordsMatch ? user : null;
        }
        catch (Exception e)
        {
            Console.WriteLine("Failed to validate user: " + username);
            Console.WriteLine(e);

            return null;
        }
    }

    private async Task<User?> TryCreateUserAsync(string username, string password)
    {
        var hashedPassword = HashHelper.HashPassword(password, out var salt);
        
        // store the hashed password and corresponding salt
        var user = new User(username, hashedPassword, salt);
        try
        {
            // if we cant create a user
            if (!await userRepository.CreateUserAsync(user))
            {
                // another user with the same username already exists
                return null;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine("Failed to create user: " + username);
            Console.WriteLine(e);

            return null;
        }
        
        return user;
    }

    private async Task<bool> TryUpdateUserAsync(User user)
    {
        try
        {
            await userRepository.UpdateUserAsync(user);
            return true;
        }
        catch (Exception e)
        {
            Console.WriteLine($"Failed to update user: {user.Username}");
            Console.WriteLine(e);
        }

        return false;
    }

    private GameSession CreateGameSession(Session session)
    {
        var lobbyId = _random.Next(10_000, 1_000_000_000);
        // keep generating ids until we have a unique one
        while (_gameSessionMap.ContainsKey(lobbyId))
        {
            // there should never be this many games, this is just here for fun ig
            if (_gameSessionMap.Count >= 999_990_000)
            {
                Console.WriteLine("womp womp");
                throw new Exception("womp womp");
            }
            
            lobbyId = _random.Next(10_000, 1_000_000_000);
        }

        // create the game session
        var gameSession = new GameSession(lobbyId, session);
        // subscribe to the completion event
        gameSession.OnGameCompleted += OnGameCompleted;
        // add it to the game session map
        _gameSessionMap.Add(lobbyId, gameSession);
        
        return gameSession;
    }

    private void OnGameCompleted(object? sender, Session e)
    {
        // when the game session is completed remove it from the active game sessions
        var gameSession = sender as GameSession;
        _gameSessionMap.Remove(gameSession!.LobbyId);
    }

    private void OnSessionDisconnected(object? sender, EventArgs args)
    {
        // called when the session disconnects
        var session = (Session) sender!;
        
        // remove the session from the active sessions list and free up its resources
        _sessions.Remove(session);
        session.Dispose();
    }

    public void Dispose()
    {
        _listener.Dispose();
    }
}