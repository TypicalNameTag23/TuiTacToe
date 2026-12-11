using System.IO.Pipelines;

namespace Common.Streams;

public class NetworkStreamProcessor(Stream stream, IDataProcessor dataProcessor, int minimumBufferSize = 512)
{
    private Pipe? _pipe;

    public Task StartAsync(CancellationToken token)
    {
        _pipe = new Pipe();
        var fillTask = FillPipeAsync(token);
        var readTask = ReadPipeAsync(token);

        return Task.WhenAll(fillTask, readTask);
    }

    private async Task FillPipeAsync(CancellationToken token)
    {
        var writer = _pipe!.Writer;
        while (!token.IsCancellationRequested)
        {
            var memory = writer.GetMemory(minimumBufferSize);
            try
            {
                var bytesRead = await stream.ReadAsync(memory, token);
                if (bytesRead == 0)
                {
                    break;
                }

                writer.Advance(bytesRead);
            }
            catch (Exception e)
            {
                Console.WriteLine("Failed to read NetworkStream into Pipe:");
                Console.WriteLine(e);
                break;
            }

            var result = await writer.FlushAsync(token);
            if (result.IsCompleted)
            {
                break;
            }
        }

        await writer.CompleteAsync();
    }

    private async Task ReadPipeAsync(CancellationToken token)
    {
        var reader = _pipe!.Reader;
        while (!token.IsCancellationRequested)
        {
            var result = await reader.ReadAsync(token);
            if (result.IsCanceled)
            {
                break;
            }

            var buffer = result.Buffer;
            var dataProcessed = dataProcessor.ProcessIncomingData(buffer);
            reader.AdvanceTo(buffer.GetPosition(dataProcessed));
            if (result.IsCompleted)
            {
                break;
            }
        }

        await reader.CompleteAsync();
    }
}