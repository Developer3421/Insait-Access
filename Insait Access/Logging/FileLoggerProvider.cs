using System.Text;

namespace Insait_Access;

/// <summary>
/// Thread-safe file logger provider that writes all application and HTTP logs to app.log
/// so console output remains clean for the interactive menu.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly object _writeLock = new();
    private readonly string _filePath;
    private StreamWriter? _writer;
    private bool _disposed;

    public FileLoggerProvider(string filePath)
    {
        _filePath = filePath;
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var stream = new FileStream(
            _filePath,
            FileMode.Append,
            FileAccess.Write,
            FileShare.ReadWrite);

        _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true
        };
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName, this);

    internal void WriteEntry(string categoryName, LogLevel logLevel, EventId eventId, string message, Exception? exception)
    {
        lock (_writeLock)
        {
            if (_disposed || _writer is null)
            {
                return;
            }

            var timestamp = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            var levelTag = GetShortLogLevel(logLevel);

            try
            {
                _writer.Write(timestamp);
                _writer.Write(" [");
                _writer.Write(levelTag);
                _writer.Write("] ");
                _writer.Write(categoryName);
                if (eventId.Id != 0)
                {
                    _writer.Write(" (");
                    _writer.Write(eventId.Id);
                    _writer.Write(')');
                }

                _writer.Write(": ");
                _writer.WriteLine(SanitizeSingleLine(message));

                if (exception is not null)
                {
                    _writer.Write("  Exception: ");
                    _writer.Write(exception.GetType().FullName);
                    _writer.Write(": ");
                    _writer.WriteLine(exception.Message);
                    if (!string.IsNullOrWhiteSpace(exception.StackTrace))
                    {
                        _writer.WriteLine(exception.StackTrace);
                    }
                }
            }
            catch (IOException)
            {
                // Avoid crashing the application if the log file is temporarily inaccessible.
            }
        }
    }

    private static string GetShortLogLevel(LogLevel logLevel) => logLevel switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "NON"
    };

    private static string SanitizeSingleLine(string value) =>
        value.Replace("\r\n", " ", StringComparison.Ordinal)
             .Replace('\n', ' ')
             .Replace('\r', ' ');

    public void Dispose()
    {
        lock (_writeLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _writer?.Dispose();
            _writer = null;
        }
    }

    private sealed class FileLogger(string categoryName, FileLoggerProvider provider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            if (string.IsNullOrEmpty(message) && exception is null)
            {
                return;
            }

            provider.WriteEntry(categoryName, logLevel, eventId, message, exception);
        }
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();
        public void Dispose() { }
    }
}
