using Client.Drawables;
using Client.Views;
using Common.Packets;
using Common.Packets.Handshake;
using Common.Packets.Leaderboard;
using Painter;
using Painter.Drawables;

namespace Client;

// Interface actions are held here
public partial class Application
{
    private static readonly Key CtrlCKey = new(ConsoleKey.C, ConsoleModifiers.Control);
    private ContentControl _contentDisplay;
    
    private async Task OnLoginButtonClickAsync(string username, string password)
    {
        // ensure that we are on the login screen and that a username and password have been presented
        if (_contentDisplay.Content is not LoginView view || string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
        {
            return;
        }
        
        // disable buttons to prevent spamming
        view.DisableButtons();
        // send login packet and wait for response
        var loginPacket = new LoginPacket(username, password);
        var response = await _serverConnectionHandler!.TrySendAndGetResponseAsync(loginPacket);
        // if the response is null or not accepted
        if (response is not { PacketType: PacketType.Accepted })
        {
            // stay on the screen and reenable the buttons
            view.EnableButtons();
            return;
        }
        
        // otherwise go the main page
        _app.QueueAction(() => _contentDisplay.Content = new MainPageView(OnCreateLobbyClickAsync, OnJoinLobbyClick, OnLeaderboardClickAsync));
    }

    private async Task OnSignUpButtonClickAsync(string username, string password)
    {
        // ensure user is on login view & that a password and username have been presented
        if (_contentDisplay.Content is not LoginView view || string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
        {
            return;
        }
        
        // disable buttons to prevent spamming
        view.DisableButtons();
        // send register packet and wait for response
        var registerPacket = new RegisterPacket(username, password);
        var response = await _serverConnectionHandler!.TrySendAndGetResponseAsync(registerPacket);
        // if the response is null or not accepted
        if (response is not { PacketType: PacketType.Accepted })
        {
            // stay on the screen and reenable the buttons
            view.EnableButtons();
            return;
        }
        
        // otherwise go the main page
        _app.QueueAction(() => _contentDisplay.Content = new MainPageView(OnCreateLobbyClickAsync, OnJoinLobbyClick, OnLeaderboardClickAsync));
    }

    private async Task OnReconnectClickAsync()
    {
        // ensure that they are disconnected 
        if (_contentDisplay.Content is not DisconnectedView view || _serverConnectionHandler!.Connected)
        {
            return;
        }

        // disable buttons to prevent spamming
        view.DisableButtons();
        // try connecting
        await ConnectToBackendAsync();
        // reenable buttons in case connecting failed
        view.EnableButtons();
    }

    private async Task OnCreateLobbyClickAsync()
    {
        // ensure the user is not in a game and on the main page
        if (_gameSessionManager.InGame || _contentDisplay.Content is not MainPageView view)
        {
            return;
        }

        // disable buttons to prevent spamming
        view.DisableButtons();
        if (!await _gameSessionManager.TryCreateGameLobby())
        {
            // reenable buttons if user wasn't allowed to create a game lobby
            view.EnableButtons();
            return;
        }
        
        // update ui and keybinds
        _app.QueueAction(() => _contentDisplay.Content = new GameView(_gameSessionManager, _app));
        _app.RemoveGlobalBoundKey(CtrlCKey);
        _app.AddGlobalKeyBind(CtrlCKey, (_, _) => { _ = LeaveLobbyAsync(); });
    }

    private void OnJoinLobbyClick()
    {
        // ensure the user is not in a game and on the main page
        if (_gameSessionManager.InGame || _contentDisplay.Content is not MainPageView)
        {
            return;
        }
        
        // update ui and keybinds
        _app.QueueAction(() => _contentDisplay.Content = new JoinLobbyView(OnJoinButtonClickAsync));
        UpdateCtrlCCloseKeyBindToBackKeyBind();
    }
    
    private async Task OnJoinButtonClickAsync(int? code)
    {
        // ensure the user is not in a game and on the join lobby page and that a code has been entered
        if (_gameSessionManager.InGame || _contentDisplay.Content is not JoinLobbyView view || code is null)
        {
            return;
        }

        // disable buttons to prevent spamming
        view.DisableButtons();
        if (!await _gameSessionManager.TryJoinLobby((int) code))
        {
            // reenable buttons if user wasn't allowed to join the lobby
            view.EnableButtons();
            return;
        }
        
        // update ui and keybinds
        _app.QueueAction(() => _contentDisplay.Content = new GameView(_gameSessionManager, _app));
        _app.RemoveGlobalBoundKey(CtrlCKey);
        _app.AddGlobalKeyBind(CtrlCKey, (_, _) => { _ = LeaveLobbyAsync(); });
    }

    private async Task OnLeaderboardClickAsync()
    {
        // ensure user is on the main page
        if (_contentDisplay.Content is not MainPageView view)
        {
            return;
        }

        // disable buttons to prevent spamming
        view.DisableButtons();
        // send packet requesting leaderboard
        var packet = new ViewLeaderboardPacket();
        var response = await _serverConnectionHandler!.TrySendAndGetResponseAsync(packet);
        if (response is not LeaderboardInformationPacket leaderboardPacket)
        {
            // if the server doesn't respond with the expected information
            // reenable the buttons
            view.EnableButtons();
            return;
        }
        
        // queue content change and keybind update
        _app.QueueAction(() => _contentDisplay.Content = new LeaderboardView(leaderboardPacket.FirstPlace, leaderboardPacket.SecondPlace, leaderboardPacket.ThirdPlace));
        UpdateCtrlCCloseKeyBindToBackKeyBind();
    }

    private void UpdateCtrlCCloseKeyBindToBackKeyBind()
    {
        // update the ctrl+c keybind to take user back to main menu instead of disconnecting
        _app.RemoveGlobalBoundKey(CtrlCKey);
        _app.AddGlobalKeyBind(CtrlCKey, (_, _) =>
        {
            _app.QueueAction(() => _contentDisplay.Content = new MainPageView(OnCreateLobbyClickAsync, OnJoinLobbyClick, OnLeaderboardClickAsync));
            _app.RemoveGlobalBoundKey(CtrlCKey);
            _app.AddGlobalKeyBind(CtrlCKey, (_, _) => { DisconnectAsync().Wait(); });
        });
    }

    private Drawable BuildApplicationContent()
    {
        return new Grid { RowDefinitions = RowDefinition.Of("1, *") }
            .SetContent(new FpsTacker(_app))
            .SetContent(_contentDisplay, row: 1);
    }
}