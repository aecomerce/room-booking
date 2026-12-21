using System.Text;

namespace RoomBooking.ConsoleClient.Logging
{
    public sealed class FileErrorLogger
    {
        private readonly string _logFilePath;

        public FileErrorLogger(string logFilePath)
        {
            _logFilePath = logFilePath;
        }

        public void Log(string context, Exception exception)
        {
            try
            {
                var directory = Path.GetDirectoryName(_logFilePath);
                if (!string.IsNullOrWhiteSpace(directory))
                    Directory.CreateDirectory(directory);

                var entry = new StringBuilder()
                    .AppendLine($"[{DateTime.UtcNow:O}] {context}")
                    .AppendLine(exception.ToString())
                    .AppendLine(new string('-', 60))
                    .ToString();

                File.AppendAllText(_logFilePath, entry, Encoding.UTF8);
            }
            catch
            {
                
            }
        }
    }
}
