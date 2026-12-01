using Common.Coding.Exceptions;
using Common.Utilities;

namespace Common.Coding;

public class ValueEncoder(Dictionary<Type, IValueCoder> coders)
{
    public byte[] Encode(Codable codable)
    {
        var encodedValues = new List<byte[]>();
        var encodedDataLength = 0;
        
        // go through each encodable value registered to this object
        foreach (var codableValue in codable.CodableValues)
        {
            // try to find an encoder
            if (!coders.TryGetValue(codableValue.Type, out var encoder))
            {
                throw new CoderNotFoundException(codableValue.Type);
            }

            // encode the value
            var encodedValue = encoder.Encode(this, codableValue);

            encodedValues.Add(encodedValue);
            // keep track of how many bytes the total amount of data is
            encodedDataLength += encodedValue.Length;
        }

        // create a new byte array and insert all the encoded data into it
        var encodedPacket = new byte[encodedDataLength];
        encodedPacket.CopyInto(encodedValues);

        return encodedPacket;
    }
}