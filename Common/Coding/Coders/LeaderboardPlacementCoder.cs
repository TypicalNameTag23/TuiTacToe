using Common.Utilities;

namespace Common.Coding.Coders;

public class LeaderboardPlacementCoder : ValueCoder<LeaderboardPlacement?>
{
    public override byte[] Encode(ValueEncoder encoder, CodableValue<LeaderboardPlacement?> value)
    {
        // defer encoding to encoder
        var encodedValue = value.Value is null ? [] : encoder.Encode(value.Value);
        var sizeBytes = encodedValue.Length;
        
        var encoded = new byte[sizeof(int) + sizeBytes];
        // encode size of data + data
        encoded.CopyInto(BitConverters.GetBytesEndianIndependent(sizeBytes), encodedValue);
        return encoded;
    }

    public override int DecodeInto(ValueDecoder decoder, CodableValue<LeaderboardPlacement?> value, byte[] data)
    {
        // get size of data
        var sizeBytes = data.GetInt(0);
        if (sizeBytes == 0)
        {
            // if its 0 then the value is null
            value.Value = null;
            return sizeof(int);
        }

        var decoded = new LeaderboardPlacement();
        // defer decoding to decoder
        decoder.TryDecodeInto(data[sizeof(int)..], decoded);
        value.Value = decoded;
        return sizeof(int) + sizeBytes;
    }
}