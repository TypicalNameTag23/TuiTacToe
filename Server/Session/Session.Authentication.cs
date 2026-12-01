using Common.Packets.Generic;
using Common.Packets.Handshake;
using Server.Data.Models;

namespace Server;

public partial class Session
{
    private readonly Func<string, string, Task<User?>> _tryCreateUserAsync;
    private readonly Func<User, Task<bool>> _tryUpdateUserAsync;
    private readonly Func<string, string, Task<User?>> _validatePasswordAsync;
    
    public User? User { get; private set; }
    public bool Authenticated => User != null;
    
    private async Task RegisterAsync(RegisterPacket packet)
    {
        // if they are already authenticated 
        if (Authenticated)
        {
            // deny
            await _packetHandler.TrySendAsync(new DeniedPacket(packet.Id, "Already logged in."));
            return;
        }
        
        // try to create a new user
        User = await _tryCreateUserAsync(packet.Username, packet.Password);
        // if the user is null then we are still unauthenticated, the username was already taken
        if (!Authenticated)
        {
            // deny
            await _packetHandler.TrySendAsync(new DeniedPacket(packet.Id, "Username is taken."));
            return;
        }
          
        // otherwise accept 
        await _packetHandler.TrySendAsync(new AcceptedPacket(packet.Id));
    }

    private async Task LoginAsync(LoginPacket packet)
    {
        // if they are already authenticated 
        if (Authenticated)
        {
            // deny
            await _packetHandler.TrySendAsync(new DeniedPacket(packet.Id, "Already logged in."));
            return;
        }
        
        // try validating the password and getting the user
        User = await _validatePasswordAsync(packet.Username, packet.Password);
        // if the user is null then we are still unauthenticated, the username was wrong or the password was wrong
        if (!Authenticated)
        {
            // deny
            await _packetHandler.TrySendAsync(new DeniedPacket(packet.Id, "Invalid username or password."));
            return;
        }
          
        // otherwise accept 
        await _packetHandler.TrySendAsync(new AcceptedPacket(packet.Id));
    }
}