using System.Net;
using System.Security.Cryptography.X509Certificates;
using Client.Views;
using Painter;
using Painter.Drawables;
using Painter.Platform;

#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider adding the 'required' modifier or declaring as nullable.

namespace Client;

/// <summary>
/// Base client class. Handles UI rendering and communication with the backend server.
/// </summary>
/// <param name="terminal">The <see cref="Terminal"/> to render the application to.</param>
/// <param name="serverAddress">The IP address of the backend server</param>
/// <param name="serverPort">The port of the backend server</param>
public partial class Application(
    Terminal terminal, 
    IPAddress serverAddress, 
    ushort serverPort) : IDisposable
{
    private Painter.Application _app;

    private CancellationTokenSource? _cancellationTokenSource;
    private ServerConnectionHandler? _serverConnectionHandler;
    private GameSessionManager _gameSessionManager;
    
    /// <summary>
    /// Called when the client disconnects
    /// todo: revise
    /// </summary>
    public EventHandler<EventArgs>? OnDisconnect;

    private X509Certificate2 _cert;

    public async Task StartAsync()
    {
        // assume we are running somewhere under the TuiTacToe directory
        // it works and im not too concerned with dev experience
        // if you are trying to run the project from outside the directory then thats your problem for now
        var directory = Directory.GetCurrentDirectory();
        while (!directory.EndsWith("TuiTacToe") && directory != $"{Path.PathSeparator}")
        {
            directory = Directory.GetParent(directory)!.FullName;
        }
        
        directory = Path.Combine(directory, "Client");

        // setup application for rendering
        _contentDisplay = new ContentControl();
        _app = new Painter.Application(terminal);
        _app.Content = BuildApplicationContent();
        _app.AddGlobalKeyBind(CtrlCKey, (_, _) => { DisconnectAsync().Wait(); });
        
        try
        {
            // read cert to verify server identity
            _cert = X509Certificate2.CreateFromPem(await File.ReadAllTextAsync(Path.Combine(directory, "cert.pem")));
            _serverConnectionHandler = new ServerConnectionHandler(serverAddress, serverPort, _cert);
            _serverConnectionHandler.OnConnectionClosed += OnDisconnectedFromBackend;
            await ConnectToBackendAsync();

            _gameSessionManager = new GameSessionManager(_serverConnectionHandler);
            _gameSessionManager.OnGameCompleted += OnGameCompleted;
            await _app.StartAsync();
        }
        catch (Exception e)
        {
            // dont allow exceptions in single application to crash all other users
            Console.WriteLine("Something occured and the application crashed, disconnecting!");
            Console.WriteLine(e);
            _ = DisconnectAsync();
        }
    }

    /// <summary>
    /// Disconnect from the backend and kill the client application
    /// </summary>
    public async Task DisconnectAsync()
    {
        if (_serverConnectionHandler != null)
        {
            await _serverConnectionHandler.DisconnectAsync();
        }
        
        _app.Kill();
        OnDisconnect?.Invoke(this, EventArgs.Empty);
    }

    private void OnGameCompleted(object? sender, bool e)
    {
        // update what going back does
        _app.RemoveGlobalBoundKey(CtrlCKey);
        _app.AddGlobalKeyBind(CtrlCKey, (_, _) =>
        {
            // update keybinds
            _app.RemoveGlobalBoundKey(CtrlCKey);
            _app.AddGlobalKeyBind(CtrlCKey, (_, _) => { DisconnectAsync().Wait(); });
            // go back to lobby
            _app.QueueAction(() => _contentDisplay.Content = new MainPageView(OnCreateLobbyClickAsync, OnJoinLobbyClick, OnLeaderboardClickAsync));
        });
    }

    private async Task LeaveLobbyAsync()
    {
        if (!_gameSessionManager.InGame)
        {
            return;
        }
        
        // remove keybind so user cant spam while waiting for response
        _app.RemoveGlobalBoundKey(CtrlCKey);
        if (!await _gameSessionManager.TryLeaveGameLobby())
        {
            // we are still in lobby, reset to prior state
            _app.AddGlobalKeyBind(CtrlCKey, (_, _) => { _ = LeaveLobbyAsync(); });
            return;
        }

        // update keybinds and queue update of displayed content on next render pass
        _app.AddGlobalKeyBind(CtrlCKey, (_, _) => { DisconnectAsync().Wait(); });
        _app.QueueAction(() => _contentDisplay.Content = new MainPageView(OnCreateLobbyClickAsync, OnJoinLobbyClick, OnLeaderboardClickAsync));
    }

    private async Task ConnectToBackendAsync()
    {
        _cancellationTokenSource = new CancellationTokenSource();
        if (await _serverConnectionHandler!.TryConnectAsync(_cancellationTokenSource))
        {
            // if we are connected go to the logon screen
            _app.QueueAction(() => _contentDisplay.Content = new LoginView(OnLoginButtonClickAsync, OnSignUpButtonClickAsync));
        }
    }

    private void OnDisconnectedFromBackend(object? s, EventArgs e)
    {
        // do nothing if we are already on disconnected screen
        if (_contentDisplay.Content is DisconnectedView)
        {
            return;
        }
        
        // send user to the disconnected screen
        _app.RemoveGlobalBoundKey(CtrlCKey);
        _app.AddGlobalKeyBind(CtrlCKey, (_, _) => { DisconnectAsync().Wait(); });
        _app.QueueAction(() => { _contentDisplay.Content = new DisconnectedView(OnReconnectClickAsync); });
    }

    public void Dispose()
    {
        _cancellationTokenSource?.Dispose();
        _serverConnectionHandler!.Dispose();
    }
}