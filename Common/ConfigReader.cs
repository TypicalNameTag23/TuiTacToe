using System.Text;

namespace Common;

/// <summary>
/// Basic config reader
/// </summary>
/// <param name="filePath">The file path of the config</param>
public class ConfigReader
{
    private readonly Dictionary<string, string> _configValues = [];

    public ConfigReader(string filePath)
    {
        using var reader = File.OpenText(filePath);
        while (!reader.EndOfStream)
        {
            var configEntry = reader.ReadLine()!;
            if (configEntry.StartsWith("//"))
            {
                continue;
            }

            if (reader.EndOfStream)
            {
                throw new Exception($"Unable to find value associated with config entry {configEntry}");
            }

            var sb = new StringBuilder();
            while (!reader.EndOfStream)
            {
                var line = reader.ReadLine()!;
                if (line.StartsWith("//"))
                {
                    continue;
                }

                line = reader.ReadLine();
                sb.AppendLine(line);
            }

            _configValues[configEntry] = sb.ToString();
        }
    }

    /// <summary>
    /// Name of the key to be read
    /// </summary>
    /// <param name="value">Name of the key</param>
    /// <returns>The key, or null if not found</returns>
    public string? ReadValue(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : _configValues.GetValueOrDefault(value);
    }
}