using System.Buffers;
using System.Diagnostics;
using Common.Decoding;
using Common.Encoding;
using Common.Streams;

namespace Common.Packets;

/// <summary>
/// Class used to send and receive packets to and from a stream
/// </summary>
public class PacketHandler(Stream stream, PacketEncoder encoder, PacketDecoder decoder, TimeSpan timeOut)
    : IDataProcessor
{
    private CancellationToken _cancellationToken;
    private uint _packetIdCounter;
    private Dictionary<ulong, AbstractResponsePacket?>? _pendingResponsePackets;
    private bool _started;

    public EventHandler<AbstractPacket>? OnPacketReceived;

    public int ProcessIncomingData(ReadOnlySequence<byte> buffer)
    {
        if (!_started)
        {
            return 0;
        }

        var bytesRead = decoder.TryReadPacket([..buffer.FirstSpan], out var packet);
        if (bytesRead == -1)
        {
            return 0;
        }

        Console.WriteLine($"Received packet: {packet} [Bytes Received: {bytesRead}]");
        if (packet is AbstractResponsePacket responsePacket && _pendingResponsePackets.ContainsKey(responsePacket.Id))
        {
            _pendingResponsePackets[responsePacket.Id] = responsePacket;
            return bytesRead;
        }

        OnPacketReceived?.Invoke(this, packet!);
        return bytesRead;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_started)
        {
            return Task.CompletedTask;
        }

        _started = true;
        _pendingResponsePackets = [];
        _cancellationToken = cancellationToken;

        var networkProcessor = new NetworkStreamProcessor(stream, this);
        return networkProcessor.StartAsync(cancellationToken);
    }

    public async Task<bool> TrySendAsync(AbstractPacket packet)
    {
        if (!_started)
        {
            return false;
        }

        if (packet is AbstractRespondablePacket responsePacket)
        {
            responsePacket.Id = _packetIdCounter++;
            _pendingResponsePackets![responsePacket.Id] = null;
        }

        try
        {
            var encoded = encoder.Encode(packet);
            await stream.WriteAsync(encoded, _cancellationToken);

            Console.WriteLine($"Sent packet: {packet} [Bytes Sent: {encoded.Length}]");
        }
        catch (Exception e)
        {
            Console.WriteLine("Failed to send packet");
            Console.WriteLine(e);

            return false;
        }

        return true;
    }

    public async Task<AbstractResponsePacket?> TrySendAndGetResponseAsync(AbstractRespondablePacket packet)
    {
        if (!_started)
        {
            return null;
        }

        try
        {
            await TrySendAsync(packet);
            return await GetResponseAsync(packet);
        }
        catch (Exception e)
        {
            Console.WriteLine("Failed to send packet");
            Console.WriteLine(e);

            return null;
        }
    }

    private Task<AbstractResponsePacket?> GetResponseAsync(AbstractRespondablePacket packet)
    {
        if (!_started)
        {
            return Task.FromResult(default(AbstractResponsePacket));
        }

        return Task.Run(() =>
        {
            var stopwatch = new Stopwatch();
            stopwatch.Start();

            while (!_cancellationToken.IsCancellationRequested)
            {
                if (_pendingResponsePackets![packet.Id] != null)
                {
                    _pendingResponsePackets.Remove(packet.Id, out var response);
                    stopwatch.Stop();

                    return response!;
                }

                if (stopwatch.Elapsed > timeOut)
                {
                    stopwatch.Stop();
                    _pendingResponsePackets.Remove(packet.Id, out _);
                    return null;
                }
            }

            // if the task gets canceled, return null
            return null;
        }, _cancellationToken);
    }
}