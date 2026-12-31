using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.OpenApi;

namespace Insait_Access;

public class Program
{
    public const string ServerUrl = "http://127.0.0.1:5000";

    public static async Task Main(string[] args)
    {
        ConfigureConsoleEncoding();

        var baseDir = AppContext.BaseDirectory;
        var dataFilePath = Path.Combine(baseDir, "users.dat");
        var logFilePath = Path.Combine(baseDir, "app.log");

        var builder = WebApplication.CreateSlimBuilder(args);

        // Bind strictly to http://127.0.0.1:5000 regardless of environment URL overrides.
        builder.Configuration["URLS"] = null;
        builder.Configuration["ASPNETCORE_URLS"] = null;
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, 5000);
        });

        // Direct all application, Kestrel, authentication, and HTTP logs to app.log so the console menu stays clean.
        builder.Logging.ClearProviders();
        var fileLoggerProvider = new FileLoggerProvider(logFilePath);
        builder.Logging.AddProvider(fileLoggerProvider);
        builder.Logging.SetMinimumLevel(LogLevel.Information);
        builder.Logging.AddFilter("Microsoft.AspNetCore.HttpLogging", LogLevel.Information);

        // Configure source-generated JSON serialization for Native AOT.
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonSerializerContext.Default);
        });

        // Register application services.
        builder.Services.AddSingleton<ApiKeyProvider>();
        builder.Services.AddSingleton(sp =>
            new FileUserStore(dataFilePath, sp.GetRequiredService<ILogger<FileUserStore>>()));

        // Configure HTTP request logging without bodies, query strings, or secret headers.
        builder.Services.AddHttpLogging(options =>
        {
            options.LoggingFields =
                HttpLoggingFields.RequestMethod |
                HttpLoggingFields.RequestPath |
                HttpLoggingFields.RequestProtocol |
                HttpLoggingFields.ResponseStatusCode |
                HttpLoggingFields.Duration;
        });

        // Configure fixed-window rate limiting for POST /login (returns 429 Too Many Requests when exceeded).
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.HttpContext.Response.ContentType = "application/json; charset=utf-8";

                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    var retrySeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
                    context.HttpContext.Response.Headers.RetryAfter = retrySeconds.ToString(CultureInfo.InvariantCulture);
                }

                var error = new ErrorResponse("Too many login attempts. Please wait before trying again.");
                await JsonSerializer.SerializeAsync(
                    context.HttpContext.Response.Body,
                    error,
                    AppJsonSerializerContext.Default.ErrorResponse,
                    cancellationToken);
            };

            options.AddPolicy("login", httpContext =>
            {
                var partitionKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 5,
                        Window = TimeSpan.FromMinutes(1),
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
            });
        });

        // Configure API-key authentication and authorization for /users endpoints.
        builder.Services
            .AddAuthentication(ApiKeyProvider.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyProvider.SchemeName, null);

        builder.Services.AddAuthorizationBuilder();

        // Configure health checks with users.dat integrity verification.
        builder.Services.AddHealthChecks()
            .AddCheck<UsersFileHealthCheck>("users_data_file");

        // Configure OpenAPI document generation with X-API-Key security definition for Swagger UI.
        builder.Services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo
                {
                    Title = "Insait Access API",
                    Version = "1.0.1",
                    Description = "Office and club user directory API (ASP.NET Core Native AOT)."
                };

                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[ApiKeyProvider.SchemeName] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey,
                    Name = ApiKeyProvider.HeaderName,
                    In = ParameterLocation.Header,
                    Description = $"Enter the API key sent in the '{ApiKeyProvider.HeaderName}' header to access /users endpoints."
                };

                return Task.CompletedTask;
            });

            options.AddOperationTransformer((operation, context, _) =>
            {
                var relativePath = context.Description.RelativePath ?? string.Empty;
                if (relativePath.StartsWith("users", StringComparison.OrdinalIgnoreCase))
                {
                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(ApiKeyProvider.SchemeName, context.Document)] = []
                    });
                }

                return Task.CompletedTask;
            });
        });

        await using var app = builder.Build();
        var logger = app.Services.GetRequiredService<ILogger<Program>>();

        // Global exception handler returning AOT-safe JSON responses without exposing internal stack traces or secrets.
        app.UseExceptionHandler(exceptionApp =>
        {
            exceptionApp.Run(async context =>
            {
                var exceptionFeature = context.Features.Get<IExceptionHandlerFeature>();
                var exception = exceptionFeature?.Error;

                int statusCode;
                string message;

                if (exception is BadHttpRequestException badRequestEx)
                {
                    statusCode = StatusCodes.Status400BadRequest;
                    message = "Invalid HTTP request payload or route parameter.";
                    logger.LogWarning("Bad HTTP request on {Path}: {Reason}", context.Request.Path, badRequestEx.Message);
                }
                else if (exception is DataFileCorruptedException corruptedEx)
                {
                    statusCode = StatusCodes.Status500InternalServerError;
                    message = corruptedEx.Message;
                    logger.LogError(corruptedEx, "Operation aborted because users.dat is corrupted.");
                }
                else
                {
                    statusCode = StatusCodes.Status500InternalServerError;
                    message = "An unexpected server error occurred.";
                    if (exception is not null)
                    {
                        logger.LogError(exception, "Unhandled exception while processing {Path}.", context.Request.Path);
                    }
                }

                context.Response.StatusCode = statusCode;
                context.Response.ContentType = "application/json; charset=utf-8";

                var errorPayload = new ErrorResponse(message);
                await JsonSerializer.SerializeAsync(
                    context.Response.Body,
                    errorPayload,
                    AppJsonSerializerContext.Default.ErrorResponse,
                    context.RequestAborted);
            });
        });

        app.UseHttpLogging();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();

        // Expose OpenAPI JSON and Swagger UI with API key authorization support.
        app.MapOpenApi();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/openapi/v1.json", "Insait Access API v1");
            options.RoutePrefix = "swagger";
            options.DocumentTitle = "Insait Access - Swagger UI";
        });

        MapEndpoints(app);

        using var cts = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cts.Cancel();
        };

        Console.CancelKeyPress += cancelHandler;

        try
        {
            await app.StartAsync(cts.Token);
            logger.LogInformation("Insait Access server started on {Url}.", ServerUrl);

            var apiKeyProvider = app.Services.GetRequiredService<ApiKeyProvider>();
            var userStore = app.Services.GetRequiredService<FileUserStore>();

            using var consoleClient = new ConsoleMenuClient(
                ServerUrl,
                apiKeyProvider,
                userStore,
                logFilePath);

            await consoleClient.RunAsync(cts.Token);
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;

            try
            {
                using var shutdownCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await app.StopAsync(shutdownCts.Token);
                logger.LogInformation("Insait Access server stopped cleanly.");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error while stopping server.");
            }

            fileLoggerProvider.Dispose();
        }
    }

    private static void MapEndpoints(WebApplication app)
    {
        // GET "/" - Self-contained Insait Access web application generated in C# with WebUtility.HtmlEncode.
        app.MapGet("/", (FileUserStore store) =>
        {
            if (store.IsCorrupted)
            {
                var corruptedHtml = HtmlPageRenderer.RenderWebApp([], isCorrupted: true, store.CorruptionReason);
                return TypedResults.Content(corruptedHtml, "text/html; charset=utf-8");
            }

            var users = store.GetAll();
            var html = HtmlPageRenderer.RenderWebApp(users);
            return TypedResults.Content(html, "text/html; charset=utf-8");
        })
        .WithName("GetUsersDirectoryHtml")
        .ExcludeFromDescription();

        // GET "/health" - Health check verifying users.dat integrity.
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            ResponseWriter = static async (context, report) =>
            {
                context.Response.ContentType = "application/json; charset=utf-8";
                var description = "OK";
                foreach (var entry in report.Entries.Values)
                {
                    if (!string.IsNullOrWhiteSpace(entry.Description))
                    {
                        description = entry.Description;
                        break;
                    }
                }

                var payload = new HealthResponse(report.Status.ToString(), description);
                await JsonSerializer.SerializeAsync(
                    context.Response.Body,
                    payload,
                    AppJsonSerializerContext.Default.HealthResponse,
                    context.RequestAborted);
            }
        });

        // POST "/login" - Password verification endpoint protected by rate limiting.
        app.MapPost("/login", Results<Ok<LoginResponse>, BadRequest<ErrorResponse>, JsonHttpResult<ErrorResponse>> (
            LoginRequest? request,
            FileUserStore store,
            HttpContext httpContext,
            ILogger<Program> logger) =>
        {
            var errors = UserValidator.ValidateLogin(request, out var email, out var password);
            if (errors.Count > 0)
            {
                return TypedResults.BadRequest(new ErrorResponse("Validation failed.", [.. errors]));
            }

            var authenticatedUser = store.Authenticate(email, password);
            if (authenticatedUser is null)
            {
                logger.LogWarning("Failed login attempt from {RemoteIp}.", httpContext.Connection.RemoteIpAddress);
                return TypedResults.Json(
                    new ErrorResponse("Invalid email or password."),
                    AppJsonSerializerContext.Default.ErrorResponse,
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            logger.LogInformation("Successful login for user Id={UserId}.", authenticatedUser.Id);
            return TypedResults.Ok(new LoginResponse("Authentication successful.", authenticatedUser));
        })
        .RequireRateLimiting("login")
        .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
        .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests)
        .WithName("Login");

        // "/users" CRUD endpoints protected by API-key AuthenticationHandler.
        var usersGroup = app.MapGroup("/users")
            .RequireAuthorization();

        usersGroup.MapGet("/", Ok<List<UserResponse>> (FileUserStore store) =>
        {
            var users = store.GetAll();
            return TypedResults.Ok(users);
        })
        .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
        .WithName("GetUsers");

        usersGroup.MapGet("/{id}", Results<Ok<UserResponse>, BadRequest<ErrorResponse>, NotFound<ErrorResponse>> (
            int id,
            FileUserStore store) =>
        {
            if (id <= 0)
            {
                return TypedResults.BadRequest(new ErrorResponse("User ID must be a positive integer."));
            }

            var user = store.GetById(id);
            return user is not null
                ? TypedResults.Ok(user)
                : TypedResults.NotFound(new ErrorResponse($"User with ID {id} was not found."));
        })
        .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
        .WithName("GetUserById");

        usersGroup.MapPost("/", Results<Created<UserResponse>, BadRequest<ErrorResponse>, Conflict<ErrorResponse>> (
            CreateUserRequest? request,
            FileUserStore store) =>
        {
            var errors = UserValidator.ValidateCreate(
                request,
                out var name,
                out var email,
                out var password,
                out var role);

            if (errors.Count > 0)
            {
                return TypedResults.BadRequest(new ErrorResponse("Validation failed.", [.. errors]));
            }

            var (status, createdUser) = store.Create(name, email, password, role);
            if (status == StoreOperationStatus.EmailConflict)
            {
                return TypedResults.Conflict(new ErrorResponse("A user with this email address already exists."));
            }

            return TypedResults.Created($"/users/{createdUser!.Id}", createdUser);
        })
        .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
        .WithName("CreateUser");

        usersGroup.MapPut("/{id}", Results<Ok<UserResponse>, BadRequest<ErrorResponse>, NotFound<ErrorResponse>, Conflict<ErrorResponse>> (
            int id,
            UpdateUserRequest? request,
            FileUserStore store) =>
        {
            if (id <= 0)
            {
                return TypedResults.BadRequest(new ErrorResponse("User ID must be a positive integer."));
            }

            var errors = UserValidator.ValidateUpdate(
                request,
                out var name,
                out var email,
                out var newPassword,
                out var role);

            if (errors.Count > 0)
            {
                return TypedResults.BadRequest(new ErrorResponse("Validation failed.", [.. errors]));
            }

            var (status, updatedUser) = store.Update(id, name, email, newPassword, role);
            return status switch
            {
                StoreOperationStatus.NotFound => TypedResults.NotFound(new ErrorResponse($"User with ID {id} was not found.")),
                StoreOperationStatus.EmailConflict => TypedResults.Conflict(new ErrorResponse("A user with this email address already exists.")),
                _ => TypedResults.Ok(updatedUser!)
            };
        })
        .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
        .WithName("UpdateUser");

        usersGroup.MapDelete("/{id}", Results<NoContent, BadRequest<ErrorResponse>, NotFound<ErrorResponse>> (
            int id,
            FileUserStore store) =>
        {
            if (id <= 0)
            {
                return TypedResults.BadRequest(new ErrorResponse("User ID must be a positive integer."));
            }

            var status = store.Delete(id);
            return status == StoreOperationStatus.NotFound
                ? TypedResults.NotFound(new ErrorResponse($"User with ID {id} was not found."))
                : TypedResults.NoContent();
        })
        .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
        .WithName("DeleteUser");
    }

    private static void ConfigureConsoleEncoding()
    {
        try
        {
            var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            Console.InputEncoding = utf8NoBom;
            Console.OutputEncoding = utf8NoBom;
        }
        catch (IOException)
        {
            // Ignore if no console handle is attached.
        }
    }
}
