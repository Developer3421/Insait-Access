namespace Insait_Access;

/// <summary>
/// Defines allowed user roles for office or club access management.
/// </summary>
public static class UserRoles
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Member = "Member";
    public const string Guest = "Guest";

    public static readonly string[] All = [Admin, Manager, Member, Guest];

    /// <summary>
    /// Validates and normalizes a role name using case-insensitive comparison.
    /// </summary>
    public static bool TryNormalize(string? role, out string normalizedRole)
    {
        normalizedRole = string.Empty;
        if (string.IsNullOrWhiteSpace(role))
        {
            return false;
        }

        var trimmed = role.Trim();
        foreach (var allowed in All)
        {
            if (string.Equals(trimmed, allowed, StringComparison.OrdinalIgnoreCase))
            {
                normalizedRole = allowed;
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Internal persistence record stored in users.dat.
/// Never exposed through HTTP responses or logs.
/// </summary>
public sealed record StoredUser(
    int Id,
    string Name,
    string Email,
    string Role,
    string PasswordHash,
    string PasswordSalt,
    int Iterations,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

/// <summary>
/// Public user representation returned by API endpoints.
/// Excludes password, password hash, and salt.
/// </summary>
public sealed record UserResponse(
    int Id,
    string Name,
    string Email,
    string Role,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public static UserResponse FromStored(StoredUser user) =>
        new(user.Id, user.Name, user.Email, user.Role, user.CreatedAtUtc, user.UpdatedAtUtc);
}

/// <summary>
/// Request payload for creating a new user (POST /users).
/// </summary>
public sealed record CreateUserRequest(
    string? Name,
    string? Email,
    string? Password,
    string? Role);

/// <summary>
/// Request payload for updating an existing user (PUT /users/{id}).
/// If Password is null, the existing password hash is retained.
/// </summary>
public sealed record UpdateUserRequest(
    string? Name,
    string? Email,
    string? Password,
    string? Role);

/// <summary>
/// Request payload for password verification (POST /login).
/// </summary>
public sealed record LoginRequest(
    string? Email,
    string? Password);

/// <summary>
/// Response payload returned on successful login.
/// </summary>
public sealed record LoginResponse(
    string Message,
    UserResponse User);

/// <summary>
/// Standard JSON error payload for 4xx and 5xx responses.
/// </summary>
public sealed record ErrorResponse(
    string Error,
    string[]? Details = null);

/// <summary>
/// Health check JSON response payload for GET /health.
/// </summary>
public sealed record HealthResponse(
    string Status,
    string Description);

/// <summary>
/// Input validation helpers for user CRUD and login requests.
/// </summary>
public static class UserValidator
{
    public const int MinNameLength = 2;
    public const int MaxNameLength = 100;
    public const int MaxEmailLength = 254;
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 128;

    public static List<string> ValidateCreate(
        CreateUserRequest? request,
        out string normalizedName,
        out string normalizedEmail,
        out string password,
        out string normalizedRole)
    {
        normalizedName = string.Empty;
        normalizedEmail = string.Empty;
        password = string.Empty;
        normalizedRole = string.Empty;

        var errors = new List<string>();
        if (request is null)
        {
            errors.Add("Request body is required.");
            return errors;
        }

        ValidateCommonFields(request.Name, request.Email, request.Role, errors, out normalizedName, out normalizedEmail, out normalizedRole);

        if (string.IsNullOrEmpty(request.Password))
        {
            errors.Add($"Password is required and must be at least {MinPasswordLength} characters long.");
        }
        else if (request.Password.Length < MinPasswordLength || request.Password.Length > MaxPasswordLength)
        {
            errors.Add($"Password must be between {MinPasswordLength} and {MaxPasswordLength} characters long.");
        }
        else
        {
            password = request.Password;
        }

        return errors;
    }

    public static List<string> ValidateUpdate(
        UpdateUserRequest? request,
        out string normalizedName,
        out string normalizedEmail,
        out string? newPassword,
        out string normalizedRole)
    {
        normalizedName = string.Empty;
        normalizedEmail = string.Empty;
        newPassword = null;
        normalizedRole = string.Empty;

        var errors = new List<string>();
        if (request is null)
        {
            errors.Add("Request body is required.");
            return errors;
        }

        ValidateCommonFields(request.Name, request.Email, request.Role, errors, out normalizedName, out normalizedEmail, out normalizedRole);

        if (request.Password is not null)
        {
            if (request.Password.Length < MinPasswordLength || request.Password.Length > MaxPasswordLength)
            {
                errors.Add($"Password must be between {MinPasswordLength} and {MaxPasswordLength} characters long when provided.");
            }
            else
            {
                newPassword = request.Password;
            }
        }

        return errors;
    }

    public static List<string> ValidateLogin(
        LoginRequest? request,
        out string normalizedEmail,
        out string password)
    {
        normalizedEmail = string.Empty;
        password = string.Empty;

        var errors = new List<string>();
        if (request is null)
        {
            errors.Add("Request body is required.");
            return errors;
        }

        if (string.IsNullOrWhiteSpace(request.Email))
        {
            errors.Add("Email is required.");
        }
        else
        {
            var trimmedEmail = request.Email.Trim();
            if (!IsValidEmail(trimmedEmail))
            {
                errors.Add("Email format is invalid.");
            }
            else
            {
                normalizedEmail = trimmedEmail;
            }
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            errors.Add("Password is required.");
        }
        else if (request.Password.Length > MaxPasswordLength)
        {
            errors.Add($"Password must not exceed {MaxPasswordLength} characters.");
        }
        else
        {
            password = request.Password;
        }

        return errors;
    }

    private static void ValidateCommonFields(
        string? name,
        string? email,
        string? role,
        List<string> errors,
        out string normalizedName,
        out string normalizedEmail,
        out string normalizedRole)
    {
        normalizedName = string.Empty;
        normalizedEmail = string.Empty;
        normalizedRole = string.Empty;

        if (string.IsNullOrWhiteSpace(name))
        {
            errors.Add("Name is required.");
        }
        else
        {
            var trimmedName = name.Trim();
            if (trimmedName.Length < MinNameLength || trimmedName.Length > MaxNameLength)
            {
                errors.Add($"Name must be between {MinNameLength} and {MaxNameLength} characters long.");
            }
            else
            {
                normalizedName = trimmedName;
            }
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            errors.Add("Email is required.");
        }
        else
        {
            var trimmedEmail = email.Trim();
            if (!IsValidEmail(trimmedEmail))
            {
                errors.Add("Email format is invalid.");
            }
            else
            {
                normalizedEmail = trimmedEmail;
            }
        }

        if (!UserRoles.TryNormalize(role, out normalizedRole))
        {
            errors.Add($"Role is invalid. Allowed roles: {string.Join(", ", UserRoles.All)}.");
        }
    }

    /// <summary>
    /// AOT-safe deterministic email address syntax check without regex backtracking.
    /// </summary>
    public static bool IsValidEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length < 3 || email.Length > MaxEmailLength)
        {
            return false;
        }

        foreach (var ch in email)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                return false;
            }
        }

        var atIndex = email.IndexOf('@');
        if (atIndex <= 0 || atIndex != email.LastIndexOf('@') || atIndex == email.Length - 1)
        {
            return false;
        }

        var localPart = email.AsSpan(0, atIndex);
        var domainPart = email.AsSpan(atIndex + 1);

        if (localPart.Length > 64 || localPart[0] == '.' || localPart[^1] == '.' || localPart.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        if (domainPart.Length < 3 || domainPart[0] == '.' || domainPart[^1] == '.' || domainPart.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        var dotIndex = domainPart.LastIndexOf('.');
        if (dotIndex <= 0 || dotIndex >= domainPart.Length - 2)
        {
            return false;
        }

        return true;
    }
}
