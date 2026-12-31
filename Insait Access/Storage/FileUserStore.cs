using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Insait_Access;

/// <summary>
/// Exception thrown when users.dat is corrupted. Prevents overwriting damaged user data.
/// </summary>
public sealed class DataFileCorruptedException(string message, Exception? innerException = null)
    : InvalidOperationException(message, innerException);

/// <summary>
/// Result status codes returned by FileUserStore mutation methods.
/// </summary>
public enum StoreOperationStatus
{
    Success,
    NotFound,
    EmailConflict
}

/// <summary>
/// Thread-safe JSON file store backed by users.dat next to the executable.
/// Uses lock synchronization, atomic temp-file replacement, and strict corruption protection
/// so a damaged users.dat file is never overwritten.
/// </summary>
public sealed class FileUserStore
{
    private readonly object _lock = new();
    private readonly string _filePath;
    private readonly ILogger<FileUserStore> _logger;
    private List<StoredUser> _users = [];
    private int _nextId = 1;
    private bool _isCorrupted;
    private string? _corruptionReason;

    public string FilePath => _filePath;

    public FileUserStore(string filePath, ILogger<FileUserStore> logger)
    {
        _filePath = filePath;
        _logger = logger;
        Initialize();
    }

    public bool IsCorrupted
    {
        get
        {
            lock (_lock)
            {
                return _isCorrupted;
            }
        }
    }

    public string? CorruptionReason
    {
        get
        {
            lock (_lock)
            {
                return _corruptionReason;
            }
        }
    }

    /// <summary>
    /// Returns all users ordered by ID without sensitive password fields.
    /// </summary>
    public List<UserResponse> GetAll()
    {
        lock (_lock)
        {
            EnsureHealthyLocked();
            var result = new List<UserResponse>(_users.Count);
            foreach (var user in _users)
            {
                result.Add(UserResponse.FromStored(user));
            }

            result.Sort(static (a, b) => a.Id.CompareTo(b.Id));
            return result;
        }
    }

    /// <summary>
    /// Finds a user by numeric ID.
    /// </summary>
    public UserResponse? GetById(int id)
    {
        lock (_lock)
        {
            EnsureHealthyLocked();
            foreach (var user in _users)
            {
                if (user.Id == id)
                {
                    return UserResponse.FromStored(user);
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Creates a new user with a PBKDF2-SHA256 hashed password and persists atomically to users.dat.
    /// </summary>
    public (StoreOperationStatus Status, UserResponse? User) Create(
        string name,
        string email,
        string password,
        string role)
    {
        // Hash outside the lock so expensive 600,000-iteration PBKDF2 work does not stall concurrent readers.
        var (hash, salt, iterations) = PasswordHasher.HashPassword(password);
        var now = DateTimeOffset.UtcNow;

        lock (_lock)
        {
            EnsureHealthyBeforeWriteLocked();

            foreach (var existing in _users)
            {
                if (string.Equals(existing.Email, email, StringComparison.OrdinalIgnoreCase))
                {
                    return (StoreOperationStatus.EmailConflict, null);
                }
            }

            var newUser = new StoredUser(
                Id: _nextId,
                Name: name,
                Email: email,
                Role: role,
                PasswordHash: hash,
                PasswordSalt: salt,
                Iterations: iterations,
                CreatedAtUtc: now,
                UpdatedAtUtc: now);

            var updatedList = new List<StoredUser>(_users.Count + 1);
            updatedList.AddRange(_users);
            updatedList.Add(newUser);

            SaveAtomicallyLocked(updatedList);

            _users = updatedList;
            _nextId++;

            _logger.LogInformation("Created user Id={UserId}, Role={Role}.", newUser.Id, newUser.Role);
            return (StoreOperationStatus.Success, UserResponse.FromStored(newUser));
        }
    }

    /// <summary>
    /// Updates an existing user and persists atomically to users.dat.
    /// </summary>
    public (StoreOperationStatus Status, UserResponse? User) Update(
        int id,
        string name,
        string email,
        string? newPassword,
        string role)
    {
        (string HashBase64, string SaltBase64, int IterationCount)? newPasswordData =
            newPassword is not null ? PasswordHasher.HashPassword(newPassword) : null;

        lock (_lock)
        {
            EnsureHealthyBeforeWriteLocked();

            var targetIndex = -1;
            for (var i = 0; i < _users.Count; i++)
            {
                if (_users[i].Id == id)
                {
                    targetIndex = i;
                }
                else if (string.Equals(_users[i].Email, email, StringComparison.OrdinalIgnoreCase))
                {
                    return (StoreOperationStatus.EmailConflict, null);
                }
            }

            if (targetIndex < 0)
            {
                return (StoreOperationStatus.NotFound, null);
            }

            var current = _users[targetIndex];
            var updatedUser = current with
            {
                Name = name,
                Email = email,
                Role = role,
                PasswordHash = newPasswordData?.HashBase64 ?? current.PasswordHash,
                PasswordSalt = newPasswordData?.SaltBase64 ?? current.PasswordSalt,
                Iterations = newPasswordData?.IterationCount ?? current.Iterations,
                UpdatedAtUtc = DateTimeOffset.UtcNow
            };

            var updatedList = new List<StoredUser>(_users);
            updatedList[targetIndex] = updatedUser;

            SaveAtomicallyLocked(updatedList);
            _users = updatedList;

            _logger.LogInformation("Updated user Id={UserId}, Role={Role}.", updatedUser.Id, updatedUser.Role);
            return (StoreOperationStatus.Success, UserResponse.FromStored(updatedUser));
        }
    }

    /// <summary>
    /// Deletes a user by ID and persists atomically to users.dat.
    /// </summary>
    public StoreOperationStatus Delete(int id)
    {
        lock (_lock)
        {
            EnsureHealthyBeforeWriteLocked();

            var targetIndex = -1;
            for (var i = 0; i < _users.Count; i++)
            {
                if (_users[i].Id == id)
                {
                    targetIndex = i;
                    break;
                }
            }

            if (targetIndex < 0)
            {
                return StoreOperationStatus.NotFound;
            }

            var updatedList = new List<StoredUser>(_users);
            updatedList.RemoveAt(targetIndex);

            SaveAtomicallyLocked(updatedList);
            _users = updatedList;

            _logger.LogInformation("Deleted user Id={UserId}.", id);
            return StoreOperationStatus.Success;
        }
    }

    /// <summary>
    /// Verifies user credentials for POST /login without holding the store lock during PBKDF2 hashing.
    /// </summary>
    public UserResponse? Authenticate(string email, string password)
    {
        StoredUser? candidate = null;

        lock (_lock)
        {
            EnsureHealthyLocked();
            foreach (var user in _users)
            {
                if (string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
                {
                    candidate = user;
                    break;
                }
            }
        }

        if (candidate is null)
        {
            PasswordHasher.VerifyDummyPassword(password);
            return null;
        }

        var isValid = PasswordHasher.VerifyPassword(
            password,
            candidate.PasswordHash,
            candidate.PasswordSalt,
            candidate.Iterations);

        return isValid ? UserResponse.FromStored(candidate) : null;
    }

    /// <summary>
    /// Performs an active integrity check of users.dat on disk for the /health endpoint.
    /// </summary>
    public (bool IsHealthy, string Description) CheckDiskHealth()
    {
        lock (_lock)
        {
            if (_isCorrupted)
            {
                return (false, $"Data file users.dat is corrupted and write-protected: {_corruptionReason}");
            }

            if (!File.Exists(_filePath))
            {
                var directory = Path.GetDirectoryName(_filePath);
                if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                {
                    return (false, "Data directory for users.dat does not exist.");
                }

                return (true, "Data file users.dat has not been created yet (0 users); storage directory is ready.");
            }

            if (!TryReadAndValidateFile(_filePath, out var usersFromDisk, out var error))
            {
                MarkCorruptedLocked(error);
                return (false, $"Data file users.dat is corrupted and write-protected: {error}");
            }

            return (true, $"Data file users.dat is healthy ({usersFromDisk.Count} user record(s)).");
        }
    }

    private void Initialize()
    {
        lock (_lock)
        {
            if (!File.Exists(_filePath))
            {
                _users = [];
                _nextId = 1;
                _isCorrupted = false;
                _logger.LogInformation("Data file {FilePath} does not exist yet. Starting with empty user store.", _filePath);
                return;
            }

            if (!TryReadAndValidateFile(_filePath, out var loadedUsers, out var error))
            {
                MarkCorruptedLocked(error);
                return;
            }

            _users = loadedUsers;
            var maxId = 0;
            foreach (var user in _users)
            {
                if (user.Id > maxId)
                {
                    maxId = user.Id;
                }
            }

            _nextId = maxId + 1;
            _isCorrupted = false;
            _logger.LogInformation("Loaded {Count} user(s) from {FilePath}.", _users.Count, _filePath);
        }
    }

    private void EnsureHealthyLocked()
    {
        if (_isCorrupted)
        {
            throw new DataFileCorruptedException(
                "Data file 'users.dat' is corrupted. Refusing to proceed so existing file contents are preserved.");
        }
    }

    private void EnsureHealthyBeforeWriteLocked()
    {
        EnsureHealthyLocked();

        // Re-verify existing file on disk before replacing it so externally corrupted files are never overwritten.
        if (File.Exists(_filePath) && !TryReadAndValidateFile(_filePath, out _, out var error))
        {
            MarkCorruptedLocked(error);
            throw new DataFileCorruptedException(
                "Data file 'users.dat' on disk is corrupted. Write aborted to prevent overwriting the damaged file.");
        }
    }

    private void MarkCorruptedLocked(string reason)
    {
        _isCorrupted = true;
        _corruptionReason = reason;
        _logger.LogError("Corrupted data file detected at {FilePath}: {Reason}. File will NOT be overwritten.", _filePath, reason);
    }

    private void SaveAtomicallyLocked(List<StoredUser> usersToSave)
    {
        EnsureHealthyLocked();

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempFilePath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(
            usersToSave,
            StorageJsonSerializerContext.Default.ListStoredUser);

        try
        {
            using (var stream = new FileStream(
                tempFilePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.WriteThrough))
            {
                stream.Write(jsonBytes);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempFilePath, _filePath, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tempFilePath);
            throw;
        }
    }

    private static void TryDeleteTempFile(string tempFilePath)
    {
        try
        {
            if (File.Exists(tempFilePath))
            {
                File.Delete(tempFilePath);
            }
        }
        catch (IOException)
        {
            // Ignore cleanup failure; the original users.dat remains untouched.
        }
    }

    private static bool TryReadAndValidateFile(string path, out List<StoredUser> users, out string error)
    {
        users = [];
        error = string.Empty;

        byte[] rawBytes;
        try
        {
            rawBytes = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Unable to read file: {ex.Message}";
            return false;
        }

        if (rawBytes.Length == 0)
        {
            error = "File is empty (expected a valid JSON array).";
            return false;
        }

        List<StoredUser>? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize(rawBytes, StorageJsonSerializerContext.Default.ListStoredUser);
        }
        catch (JsonException ex)
        {
            error = $"Invalid JSON format: {ex.Message}";
            return false;
        }

        if (parsed is null)
        {
            error = "Root JSON value is null (expected a JSON array).";
            return false;
        }

        var seenIds = new HashSet<int>();
        var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in parsed)
        {
            if (item is null)
            {
                error = "User array contains a null entry.";
                return false;
            }

            if (item.Id <= 0 || !seenIds.Add(item.Id))
            {
                error = $"Invalid or duplicate user ID detected: {item.Id}.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(item.Name) ||
                !UserValidator.IsValidEmail(item.Email) ||
                !seenEmails.Add(item.Email) ||
                !UserRoles.TryNormalize(item.Role, out _) ||
                string.IsNullOrWhiteSpace(item.PasswordHash) ||
                string.IsNullOrWhiteSpace(item.PasswordSalt) ||
                item.Iterations < PasswordHasher.Iterations)
            {
                error = $"Invalid or incomplete record fields for user ID {item.Id}.";
                return false;
            }
        }

        users = parsed;
        return true;
    }
}

/// <summary>
/// ASP.NET Core Health Check verifying that users.dat is readable and uncorrupted.
/// </summary>
public sealed class UsersFileHealthCheck(FileUserStore store) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var (isHealthy, description) = store.CheckDiskHealth();
        return Task.FromResult(isHealthy
            ? HealthCheckResult.Healthy(description)
            : HealthCheckResult.Unhealthy(description));
    }
}
