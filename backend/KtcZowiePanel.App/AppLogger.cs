using System.Text;

namespace KtcZowiePanel.App;

internal static class AppLogger
{
    private const long MaxBytes = 1_500_000;
    private static readonly object Gate = new();
    private static readonly Queue<string> Ring = new(240);
    public static string LogDirectory => Path.Combine(ProfileStore.DataFolder, "logs");
    public static string LogFilePath => Path.Combine(LogDirectory, "zdeck.log");

    public static void Info(string category, string message) => Write("INFO", category, message);
    public static void Warn(string category, string message) => Write("WARN", category, message);
    public static void Error(string category, string message, Exception? ex = null) =>
        Write("ERROR", category, ex == null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}");

    public static string[] GetRecentLines(int maxCount = 160)
    {
        lock (Gate)
        {
            if (Ring.Count > 0) return Ring.TakeLast(Math.Clamp(maxCount, 1, 240)).ToArray();
        }
        try
        {
            if (!File.Exists(LogFilePath)) return [];
            return File.ReadLines(LogFilePath, Encoding.UTF8).TakeLast(Math.Clamp(maxCount, 1, 240)).ToArray();
        }
        catch { return []; }
    }

    private static void Write(string level, string category, string message)
    {
        string clean = message.Replace('\r', ' ').Replace('\n', ' ');
        string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] [{category}] {clean}";
        lock (Gate)
        {
            if (Ring.Count == 240) Ring.Dequeue();
            Ring.Enqueue(line);
            try
            {
                Directory.CreateDirectory(LogDirectory);
                var info = new FileInfo(LogFilePath);
                if (info.Exists && info.Length > MaxBytes)
                {
                    string rotated = LogFilePath + ".1";
                    File.Move(LogFilePath, rotated, overwrite: true);
                }
                File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch { /* Diagnostics must never break normal operation. */ }
        }
    }
}
