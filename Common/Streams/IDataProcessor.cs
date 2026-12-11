using System.Buffers;

namespace Common.Streams;

/// <summary>
/// Contract used to declare that a class can process an incoming buffer of bytes
/// </summary>
public interface IDataProcessor
{
    /// <summary>
    /// Processes the provided buffer for data that can be decoded
    /// </summary>
    /// <param name="buffer">The buffer of data to read from</param>
    /// <returns>The amount of bytes decoded from the buffer</returns>
    public int ProcessIncomingData(ReadOnlySequence<byte> buffer);
}