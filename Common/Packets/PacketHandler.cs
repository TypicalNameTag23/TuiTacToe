using System.Buffers;
using System.Diagnostics;
using System.Net.Sockets;
using Common.Decoding;
using Common.Encoding;
using Common.Packets;
using Common.Utilities;

namespace Common;

public class PacketHandler
{
     private ulong _totalBytesReceived;
     private ulong _totalBytesSent;
     
     private uint _packetIdCounter;
     private readonly TimeSpan _timeOut;
     private CancellationToken _cancellationToken;

     private readonly Dictionary<ulong, AbstractResponsePacket?> _pendingResponsePackets = [];
     private readonly Stream _stream;
     private readonly PacketEncoder _encoder;
     private readonly PacketDecoder _decoder;

     public EventHandler<AbstractPacket>? OnPacketReceived;

     public PacketHandler(Stream stream, PacketEncoder encoder, PacketDecoder decoder, TimeSpan timeOut)
     {
          _stream = stream;
          _encoder = encoder;
          _decoder = decoder;
          _timeOut = timeOut;
     }

     public async Task StartAsync(CancellationToken cancellationToken)
     {
          _cancellationToken = cancellationToken;

          // create new network stream processor to read incoming data on stream into buffer
          // tell it to call ProcessIncomingData function when there is data in buffer
          var networkProcessor = new NetworkStreamProcessor(_stream, ProcessIncomingData);
          await networkProcessor.StartAsync(cancellationToken);
     }
     
     public async Task<bool> TrySendAsync(AbstractPacket packet)
     {
          // if the packet is a respondable packet, give it an id so that we can monitor for a response
          if (packet is AbstractRespondablePacket responsePacket)
          {
               responsePacket.Id = _packetIdCounter++;
               _pendingResponsePackets[responsePacket.Id] = null;
          }
          
          try
          {
               // encode the packet and write the bytes to the stream
               var encoded = _encoder.Encode(packet);
               await _stream.WriteAsync(encoded, _cancellationToken);
               
               _totalBytesSent += (uint) encoded.Length;
               Console.WriteLine($"Sent packet: {packet} [Bytes Sent: {encoded.Length} | Total Bytes Sent: {_totalBytesSent}]");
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
          var stopwatch = new Stopwatch();
          stopwatch.Start();
          
          // run new nonblocking task to wait for response
          return Task.Run(() =>
          {
               // while not canceled
               while (!_cancellationToken.IsCancellationRequested)
               {
                    // check to see if the response has arrived
                    if (_pendingResponsePackets[packet.Id] != null)
                    {
                         // if so, remove it from the dictionary of pending responses and return the response
                         _pendingResponsePackets.Remove(packet.Id, out var response);
                         stopwatch.Stop();

                         return response!;
                    }

                    // otherwise check if the timeout has elapsed
                    if (stopwatch.Elapsed > _timeOut)
                    {
                         // if so, remove the pending packet and return null
                         stopwatch.Stop();
                         _pendingResponsePackets.Remove(packet.Id, out _);
                         return null;
                    }
               }
               
               // if the task gets canceled, return null
               return null;
          }, _cancellationToken);
     }

     private int ProcessIncomingData(ReadOnlySequence<byte> buffer)
     {
          // try decoding a packet from the provided buffer
          var bytesRead = _decoder.TryReadPacket([..buffer.FirstSpan], out var packet);
          if (bytesRead == -1)
          {
               // if nothing was decoded, dont remove anything from the buffer
               return -1;
          }
          
          _totalBytesReceived += (ulong) bytesRead;
          Console.WriteLine($"Received packet: {packet} [Bytes Received: {bytesRead} | Total Bytes Received: {_totalBytesReceived}]");
          // if the packet is responding to something that we are waiting for a response for
          if (packet is AbstractResponsePacket responsePacket && _pendingResponsePackets.ContainsKey(responsePacket.Id))
          {
               // add it so that the response task will pick it up
               _pendingResponsePackets[responsePacket.Id] = responsePacket;
               return bytesRead;
          }
          
          // otherwise generically notify any listeners that a packet was received
          OnPacketReceived?.Invoke(this, packet!);
          return bytesRead;
     }
}