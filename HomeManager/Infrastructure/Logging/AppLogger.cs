using System.IO;

namespace HomeManager.Infrastructure.Logging
{
    public class AppLogger
    {
        private readonly string _dir;
        private readonly object _lock = new();

        public AppLogger(string dir = "Logs")
        {
            _dir = dir;
            Directory.CreateDirectory(_dir);
        }

        public void Info(string msg)    => Write("INFO ", msg);
        public void Warning(string msg) => Write("WARN ", msg);
        public void Error(string msg)   => Write("ERROR", msg);

        private void Write(string level, string msg)
        {
            lock (_lock)
            {
                var line = $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] {msg}";
                File.AppendAllText(Path.Combine(_dir, $"{DateTime.Now:yyyy-MM-dd}.log"),
                                   line + Environment.NewLine);
            }
        }
    }
}
