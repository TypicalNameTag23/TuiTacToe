using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Common;
using Common.Coding.Decoding;
using Common.Encoding;
using Common.Packets.Game;
using Common.Packets.Generic;
using Common.Packets.Handshake;

Console.WriteLine("Select script to run:");
Console.WriteLine("1: Generate config files and SSH Server keys");
Console.WriteLine("2: Throughput test");
var input = Console.ReadLine();

switch (input)
{
    case "1":
    {
        var baseDirectory = Directory.GetCurrentDirectory();
        while (!baseDirectory.EndsWith("TuiTacToe") && baseDirectory != $"{Path.PathSeparator}")
        {
            baseDirectory = Directory.GetParent(baseDirectory)!.FullName;
        }
        
        Console.WriteLine(baseDirectory);
        var clientDirectory = Path.Join(baseDirectory, "SshClient");
        if (!Directory.Exists(clientDirectory))
        {
            Console.WriteLine("Unable to find SshClient project directory, does it exist?");
            return;
        }
        
        var serverDirectory = Path.Join(baseDirectory, "Server");
        if (!Directory.Exists(serverDirectory))
        {
            Console.WriteLine("Unable to find Server project directory, does it exist?");
            return;
        }

        FileStream clientConfigFileStream;
        var configFilePath = Path.Combine(clientDirectory, "config.txt");
        if (!File.Exists(configFilePath))
        {
            clientConfigFileStream = File.Create(configFilePath);
        }
        else
        {
            clientConfigFileStream = File.OpenWrite(configFilePath);
        }
        
        var rsa = RSA.Create(2048);
        var ecdsa256 = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var ecdsa384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var ecdsa521 = ECDsa.Create(ECCurve.NamedCurves.nistP521);
        
        clientConfigFileStream.Write(Encoding.ASCII.GetBytes($"RSA_KEY{Environment.NewLine}{rsa.ExportPkcs8PrivateKeyPem()}{Environment.NewLine}{Environment.NewLine}"));
        clientConfigFileStream.Write(Encoding.ASCII.GetBytes($"EDCSA_NISTP256_KEY{Environment.NewLine}{ecdsa256.ExportPkcs8PrivateKeyPem()}{Environment.NewLine}{Environment.NewLine}"));
        clientConfigFileStream.Write(Encoding.ASCII.GetBytes($"EDCSA_NISTP384_KEY{Environment.NewLine}{ecdsa384.ExportPkcs8PrivateKeyPem()}{Environment.NewLine}{Environment.NewLine}"));
        clientConfigFileStream.Write(Encoding.ASCII.GetBytes($"EDCSA_NISTP521_KEY{Environment.NewLine}{ecdsa521.ExportPkcs8PrivateKeyPem()}"));
        clientConfigFileStream.Dispose();
        rsa.Dispose();
        ecdsa256.Dispose();
        ecdsa384.Dispose();
        ecdsa521.Dispose();
        
        FileStream serverConfigFileStream;
        var serverConfigFilePath = Path.Combine(serverDirectory, "config.txt");
        if (!File.Exists(configFilePath))
        {
            serverConfigFileStream = File.Create(serverConfigFilePath);
        }
        else
        {
            serverConfigFileStream = File.OpenWrite(serverConfigFilePath);
        }
        
        serverConfigFileStream.Write("CONNECTION_STRING"u8);
        serverConfigFileStream.Dispose();
        
        Console.WriteLine("Created config files.");
        
        break;
    }
    // case "2":
    // {
    //     var baseDirectory = Directory.GetCurrentDirectory();
    //     while (!baseDirectory.EndsWith("TuiTacToe") && baseDirectory != $"{Path.PathSeparator}")
    //     {
    //         baseDirectory = Directory.GetParent(baseDirectory)!.FullName;
    //     }
    //     
    //     Console.WriteLine(baseDirectory);
    //     var clientDirectory = Path.Join(baseDirectory, "SshServer");
    //     if (!Directory.Exists(clientDirectory))
    //     {
    //         Console.WriteLine("Unable to find SshServer project directory, does it exist?");
    //         return;
    //     }
    //
    //     FileStream fileStream;
    //     var configFilePath = Path.Combine(clientDirectory, "cert.pem");
    //     if (!File.Exists(configFilePath))
    //     {
    //         fileStream = File.Create(configFilePath);
    //     }
    //     else
    //     {
    //         File.WriteAllText(configFilePath, string.Empty);
    //         fileStream = File.OpenWrite(configFilePath);
    //     }
    //
    //     using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    //     var req = new CertificateRequest($"CN=localhost", key, HashAlgorithmName.SHA256);
    //     using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),
    //         DateTimeOffset.UtcNow.AddYears(5));
    //     
    //     using var cert2 = X509CertificateLoader.LoadPkcs12(cert.Export(X509ContentType.Pkcs12), null);
    //     
    //     fileStream.Write(Encoding.ASCII.GetBytes(cert2.ExportCertificatePem()));
    //     fileStream.Close();
    //
    //     Console.WriteLine(cert2.GetRSAPrivateKey()!.ExportRSAPrivateKeyPem());
    //     var pem2 = X509Certificate2.CreateFromPem(File.ReadAllText(Path.Combine(clientDirectory, "cert.pem")));
    //     
    //     break;
    // }
    case "2":
    {
        

        var packetEncoder = PacketEncoderFactory
            .New()
            .WithDefaultEncoders()
            .Create();

        var packetDecoder = PacketDecoderFactory
            .New()
            .WithDefaultDecoders()
            .WithDefaultPackets()
            .Create();
        
        var listener = new TcpListener(IPAddress.Any, 4646);
        listener.Start();
        
        var client = new TcpClient();
        client.Connect("127.0.0.1", 4646);
        
        var server = listener.AcceptTcpClient();
        var serverPacketHandler = new PacketHandler(server.GetStream(), packetEncoder, packetDecoder, TimeSpan.FromSeconds(5));
        var clientPacketHandler = new PacketHandler(client.GetStream(), packetEncoder, packetDecoder, TimeSpan.FromSeconds(5));
        serverPacketHandler.StartAsync(CancellationToken.None);
        clientPacketHandler.StartAsync(CancellationToken.None);
        
        var received = false;
        serverPacketHandler.OnPacketReceived += (_, _) =>
        {
            received = true;
        };
        
        var totalBytesReceivedField = serverPacketHandler
            .GetType()
            .GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(f => f.Name == "_totalBytesReceived")
            .First();
        
        var timer = new Stopwatch();
        var averagesCalculated = 0;
        var averageTime = 0.0;
        var totalTime = 0.0;
        var numPackets = 100_000;
        // var packet = new LobbyJoinInformationPacket("hello world this is a long username", 1000000);
        // var packet = new OpponentConnectedPacket("Hello World this is a game");
        var packet = new BoardPlayedPacket(1, 1);
        while (averagesCalculated < numPackets)
        {
            timer.Restart();
            clientPacketHandler.TrySendAsync(packet).Wait();            
            while (!received)
            {
                //
            }
            timer.Stop();
            totalTime += timer.Elapsed.TotalMicroseconds;
            averageTime = ((averageTime * averagesCalculated + timer.Elapsed.TotalMicroseconds) / ++averagesCalculated);
            received = false;
        }
        
        var bytesSent = totalBytesReceivedField.GetValue(serverPacketHandler);
        totalBytesReceivedField.SetValue(serverPacketHandler, (ulong) 0);
        
        var averagesCalculatedResp = 0;
        var averageTimeResp = 0.0;
        var totalTimeResp = 0.0;
        var numPacketsResp = 100_0000;
        var packetResp = new OpenConnectionPacket();
        serverPacketHandler.OnPacketReceived += (_, p) =>
        {
            serverPacketHandler.TrySendAsync(new AcceptedPacket(((AbstractRespondablePacket)p).Id));
        };
        
        while (averagesCalculatedResp < numPacketsResp)
        {
            timer.Restart();
            clientPacketHandler.TrySendAndGetResponseAsync(packetResp).Wait();            
            timer.Stop();
            totalTimeResp += timer.Elapsed.TotalMicroseconds;
            averageTimeResp = ((averageTimeResp * averagesCalculatedResp + timer.Elapsed.TotalMicroseconds) / ++averagesCalculatedResp);
            received = false;
        }

        
        var cTotalBytesReceivedField = clientPacketHandler
            .GetType()
            .GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(f => f.Name == "_totalBytesReceived")
            .First();
        
        Console.WriteLine($"Send {numPackets} packets in {totalTime * 0.000001} seconds. The time for a packet to transfer was {averageTime * 0.001}ms. ({bytesSent} bytes)");
        Console.WriteLine($"Got a response for {numPacketsResp} packets in {totalTimeResp * 0.000001} seconds. The time for a response was {averageTimeResp * 0.001}ms. ({(ulong) cTotalBytesReceivedField.GetValue(clientPacketHandler) + (ulong) totalBytesReceivedField.GetValue(serverPacketHandler)} bytes");
        break;
    }
    default:
    {
        Console.WriteLine("Unknown input.");
        break;
    }
}