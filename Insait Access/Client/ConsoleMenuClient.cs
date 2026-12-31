using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Insait_Access;

/// <summary>
/// Interactive console client that communicates with the local HTTP server exclusively via HttpClient.
/// </summary>
public sealed class ConsoleMenuClient : IDisposable
{
    private readonly HttpClient _apiClient;
    private readonly HttpClient _publicClient;
    private readonly ApiKeyProvider _apiKeyProvider;
    private readonly FileUserStore _userStore;
    private readonly string _baseUrl;
    private readonly string _logFilePath;

    public ConsoleMenuClient(
        string baseUrl,
        ApiKeyProvider apiKeyProvider,
        FileUserStore userStore,
        string logFilePath)
    {
        _baseUrl = baseUrl;
        _apiKeyProvider = apiKeyProvider;
        _userStore = userStore;
        _logFilePath = logFilePath;

        _apiClient = new HttpClient(new SocketsHttpHandler { UseProxy = false })
        {
            BaseAddress = new Uri(baseUrl),
            Timeout = TimeSpan.FromSeconds(15)
        };
        _apiClient.DefaultRequestHeaders.Add(ApiKeyProvider.HeaderName, _apiKeyProvider.ApiKey);

        _publicClient = new HttpClient(new SocketsHttpHandler { UseProxy = false })
        {
            BaseAddress = new Uri(baseUrl),
            Timeout = TimeSpan.FromSeconds(15)
        };
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        PrintBanner();

        while (!cancellationToken.IsCancellationRequested)
        {
            PrintMenu();
            Console.Write("Select an option [0-7]: ");

            var choice = ReadLineSafe();
            if (choice is null)
            {
                Console.WriteLine();
                Console.WriteLine("Input stream closed. Shutting down...");
                break;
            }

            choice = choice.Trim();
            Console.WriteLine();

            try
            {
                switch (choice)
                {
                    case "1":
                        await ListUsersAsync(cancellationToken);
                        break;
                    case "2":
                        await GetUserByIdAsync(cancellationToken);
                        break;
                    case "3":
                        await CreateUserAsync(cancellationToken);
                        break;
                    case "4":
                        await UpdateUserAsync(cancellationToken);
                        break;
                    case "5":
                        await DeleteUserAsync(cancellationToken);
                        break;
                    case "6":
                        await LoginAsync(cancellationToken);
                        break;
                    case "7":
                        await CheckHealthAsync(cancellationToken);
                        break;
                    case "0":
                    case "exit":
                    case "quit":
                        Console.WriteLine("Stopping server and exiting Insait Access...");
                        return;
                    default:
                        Console.WriteLine("Unknown option. Please enter a number from 0 to 7.");
                        break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"HTTP communication error: {ex.Message}");
            }
            catch (TaskCanceledException)
            {
                Console.WriteLine("Request timed out.");
            }
        }
    }

    private void PrintBanner()
    {
        Console.WriteLine("============================================================");
        Console.WriteLine("           INSAIT ACCESS v1.0.1 (Server + Client)           ");
        Console.WriteLine("============================================================");
        Console.WriteLine($"  Server URL   : {_baseUrl}");
        Console.WriteLine($"  Web Directory: {_baseUrl}/");
        Console.WriteLine($"  Health Check : {_baseUrl}/health");
        Console.WriteLine($"  Swagger UI   : {_baseUrl}/swagger");
        Console.WriteLine($"  Data File    : {_userStore.FilePath}");
        Console.WriteLine($"  Log File     : {_logFilePath}");
        Console.WriteLine("------------------------------------------------------------");

        if (_apiKeyProvider.IsGenerated)
        {
            Console.WriteLine("  API Key (generated for this session; header X-API-Key):");
            Console.WriteLine($"  {_apiKeyProvider.ApiKey}");
        }
        else
        {
            Console.WriteLine("  API Key      : Loaded from API_KEY environment variable");
        }

        if (_userStore.IsCorrupted)
        {
            Console.WriteLine("------------------------------------------------------------");
            Console.WriteLine("  [WARNING] users.dat is CORRUPTED and write-protected!");
            Console.WriteLine($"  Reason: {_userStore.CorruptionReason}");
            Console.WriteLine("  Existing file will NOT be overwritten.");
        }

        Console.WriteLine("============================================================");
    }

    private static void PrintMenu()
    {
        Console.WriteLine();
        Console.WriteLine("--- Menu ---");
        Console.WriteLine("  1. List all users       (GET /users)");
        Console.WriteLine("  2. Get user by ID       (GET /users/{id})");
        Console.WriteLine("  3. Create user          (POST /users)");
        Console.WriteLine("  4. Update user          (PUT /users/{id})");
        Console.WriteLine("  5. Delete user          (DELETE /users/{id})");
        Console.WriteLine("  6. Verify user password (POST /login)");
        Console.WriteLine("  7. Check health status  (GET /health)");
        Console.WriteLine("  0. Exit");
    }

    private async Task ListUsersAsync(CancellationToken cancellationToken)
    {
        using var response = await _apiClient.GetAsync("/users", cancellationToken);
        PrintStatusCode(response.StatusCode);

        if (!response.IsSuccessStatusCode)
        {
            await PrintErrorBodyAsync(response, cancellationToken);
            return;
        }

        var users = await response.Content.ReadFromJsonAsync(
            AppJsonSerializerContext.Default.ListUserResponse,
            cancellationToken);

        if (users is null || users.Count == 0)
        {
            Console.WriteLine("No users found.");
            return;
        }

        Console.WriteLine($"{"ID",-5} {"Name",-24} {"Email",-30} {"Role",-10}");
        Console.WriteLine(new string('-', 72));
        foreach (var user in users)
        {
            Console.WriteLine($"{user.Id,-5} {Truncate(user.Name, 24),-24} {Truncate(user.Email, 30),-30} {user.Role,-10}");
        }
    }

    private async Task GetUserByIdAsync(CancellationToken cancellationToken)
    {
        Console.Write("Enter user ID: ");
        var rawId = ReadLineSafe()?.Trim();
        if (string.IsNullOrEmpty(rawId))
        {
            Console.WriteLine("Cancelled: ID is required.");
            return;
        }

        using var response = await _apiClient.GetAsync($"/users/{Uri.EscapeDataString(rawId)}", cancellationToken);
        PrintStatusCode(response.StatusCode);

        if (!response.IsSuccessStatusCode)
        {
            await PrintErrorBodyAsync(response, cancellationToken);
            return;
        }

        var user = await response.Content.ReadFromJsonAsync(
            AppJsonSerializerContext.Default.UserResponse,
            cancellationToken);

        if (user is not null)
        {
            PrintUserDetails(user);
        }
    }

    private async Task CreateUserAsync(CancellationToken cancellationToken)
    {
        Console.Write("Name: ");
        var name = ReadLineSafe();

        Console.Write("Email: ");
        var email = ReadLineSafe();

        Console.Write($"Role ({string.Join("/", UserRoles.All)}): ");
        var role = ReadLineSafe();

        Console.Write("Password (min 8 chars): ");
        var password = ReadPassword();

        var payload = new CreateUserRequest(name, email, password, role);
        using var response = await _apiClient.PostAsJsonAsync(
            "/users",
            payload,
            AppJsonSerializerContext.Default.CreateUserRequest,
            cancellationToken);

        PrintStatusCode(response.StatusCode);

        if (!response.IsSuccessStatusCode)
        {
            await PrintErrorBodyAsync(response, cancellationToken);
            return;
        }

        var created = await response.Content.ReadFromJsonAsync(
            AppJsonSerializerContext.Default.UserResponse,
            cancellationToken);

        if (created is not null)
        {
            Console.WriteLine("User created successfully:");
            PrintUserDetails(created);
        }
    }

    private async Task UpdateUserAsync(CancellationToken cancellationToken)
    {
        Console.Write("Enter user ID to update: ");
        var rawId = ReadLineSafe()?.Trim();
        if (string.IsNullOrEmpty(rawId))
        {
            Console.WriteLine("Cancelled: ID is required.");
            return;
        }

        Console.Write("New Name: ");
        var name = ReadLineSafe();

        Console.Write("New Email: ");
        var email = ReadLineSafe();

        Console.Write($"New Role ({string.Join("/", UserRoles.All)}): ");
        var role = ReadLineSafe();

        Console.Write("New Password (min 8 chars, or press Enter to keep current): ");
        var passwordInput = ReadPassword();
        var newPassword = string.IsNullOrEmpty(passwordInput) ? null : passwordInput;

        var payload = new UpdateUserRequest(name, email, newPassword, role);
        using var response = await _apiClient.PutAsJsonAsync(
            $"/users/{Uri.EscapeDataString(rawId)}",
            payload,
            AppJsonSerializerContext.Default.UpdateUserRequest,
            cancellationToken);

        PrintStatusCode(response.StatusCode);

        if (!response.IsSuccessStatusCode)
        {
            await PrintErrorBodyAsync(response, cancellationToken);
            return;
        }

        var updated = await response.Content.ReadFromJsonAsync(
            AppJsonSerializerContext.Default.UserResponse,
            cancellationToken);

        if (updated is not null)
        {
            Console.WriteLine("User updated successfully:");
            PrintUserDetails(updated);
        }
    }

    private async Task DeleteUserAsync(CancellationToken cancellationToken)
    {
        Console.Write("Enter user ID to delete: ");
        var rawId = ReadLineSafe()?.Trim();
        if (string.IsNullOrEmpty(rawId))
        {
            Console.WriteLine("Cancelled: ID is required.");
            return;
        }

        Console.Write($"Confirm deletion of user #{rawId}? [y/N]: ");
        var confirm = ReadLineSafe()?.Trim();
        if (!string.Equals(confirm, "y", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(confirm, "yes", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("Deletion cancelled.");
            return;
        }

        using var response = await _apiClient.DeleteAsync($"/users/{Uri.EscapeDataString(rawId)}", cancellationToken);
        PrintStatusCode(response.StatusCode);

        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            Console.WriteLine($"User #{rawId} deleted.");
            return;
        }

        await PrintErrorBodyAsync(response, cancellationToken);
    }

    private async Task LoginAsync(CancellationToken cancellationToken)
    {
        Console.Write("Email: ");
        var email = ReadLineSafe();

        Console.Write("Password: ");
        var password = ReadPassword();

        var payload = new LoginRequest(email, password);
        using var response = await _publicClient.PostAsJsonAsync(
            "/login",
            payload,
            AppJsonSerializerContext.Default.LoginRequest,
            cancellationToken);

        PrintStatusCode(response.StatusCode);

        if (!response.IsSuccessStatusCode)
        {
            await PrintErrorBodyAsync(response, cancellationToken);
            return;
        }

        var loginResult = await response.Content.ReadFromJsonAsync(
            AppJsonSerializerContext.Default.LoginResponse,
            cancellationToken);

        if (loginResult is not null)
        {
            Console.WriteLine(loginResult.Message);
            PrintUserDetails(loginResult.User);
        }
    }

    private async Task CheckHealthAsync(CancellationToken cancellationToken)
    {
        using var response = await _publicClient.GetAsync("/health", cancellationToken);
        PrintStatusCode(response.StatusCode);

        var health = await response.Content.ReadFromJsonAsync(
            AppJsonSerializerContext.Default.HealthResponse,
            cancellationToken);

        if (health is not null)
        {
            Console.WriteLine($"  Status     : {health.Status}");
            Console.WriteLine($"  Description: {health.Description}");
        }
    }

    private static void PrintStatusCode(HttpStatusCode statusCode)
    {
        Console.WriteLine($"HTTP {(int)statusCode} ({statusCode})");
    }

    private static void PrintUserDetails(UserResponse user)
    {
        Console.WriteLine($"  ID         : {user.Id.ToString(CultureInfo.InvariantCulture)}");
        Console.WriteLine($"  Name       : {user.Name}");
        Console.WriteLine($"  Email      : {user.Email}");
        Console.WriteLine($"  Role       : {user.Role}");
        Console.WriteLine($"  Created UTC: {user.CreatedAtUtc:yyyy-MM-dd HH:mm:ss}");
        Console.WriteLine($"  Updated UTC: {user.UpdatedAtUtc:yyyy-MM-dd HH:mm:ss}");
    }

    private static async Task PrintErrorBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        try
        {
            var error = JsonSerializer.Deserialize(raw, AppJsonSerializerContext.Default.ErrorResponse);
            if (error is not null)
            {
                Console.WriteLine($"  Error: {error.Error}");
                if (error.Details is { Length: > 0 })
                {
                    foreach (var detail in error.Details)
                    {
                        Console.WriteLine($"    - {detail}");
                    }
                }

                return;
            }
        }
        catch (JsonException)
        {
            // Fall through to print raw response text if non-JSON was returned.
        }

        Console.WriteLine($"  Response: {raw}");
    }

    private static string? ReadLineSafe()
    {
        try
        {
            var line = Console.ReadLine();
            return line?.TrimStart('\uFEFF');
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads a password from the console while masking typed characters with asterisks.
    /// Falls back to Console.ReadLine when standard input is redirected.
    /// </summary>
    private static string ReadPassword()
    {
        if (Console.IsInputRedirected)
        {
            return ReadLineSafe() ?? string.Empty;
        }

        var buffer = new StringBuilder();
        while (true)
        {
            var keyInfo = Console.ReadKey(intercept: true);
            if (keyInfo.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                break;
            }

            if (keyInfo.Key == ConsoleKey.Backspace)
            {
                if (buffer.Length > 0)
                {
                    buffer.Length--;
                    Console.Write("\b \b");
                }

                continue;
            }

            if (!char.IsControl(keyInfo.KeyChar))
            {
                buffer.Append(keyInfo.KeyChar);
                Console.Write('*');
            }
        }

        return buffer.ToString();
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : string.Concat(value.AsSpan(0, maxLength - 3), "...");

    public void Dispose()
    {
        _apiClient.Dispose();
        _publicClient.Dispose();
    }
}
