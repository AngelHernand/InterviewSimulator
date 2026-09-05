using System.Text;
using System.Threading.RateLimiting;
using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .MinimumLevel.Information()
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Host.UseSerilog();

    // ---------- JWT (mismo secreto que interview-api vía env vars) ----------
    var jwtSecret = builder.Configuration["JwtSettings:Secret"]
        ?? throw new InvalidOperationException("JwtSettings:Secret no configurado");
    var jwtIssuer = builder.Configuration["JwtSettings:Issuer"] ?? "UsersAPI";
    var jwtAudience = builder.Configuration["JwtSettings:Audience"] ?? "UsersAPI";

    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = false;
            options.SaveToken = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwtIssuer,
                ValidAudience = jwtAudience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
                ClockSkew = TimeSpan.FromSeconds(30)
            };
        });

    builder.Services.AddAuthorization();

    // ---------- CORS centralizado ----------
    builder.Services.AddCors(o => o.AddPolicy("AllowFrontend", p =>
        p.AllowAnyOrigin()
         .AllowAnyHeader()
         .AllowAnyMethod()));

    // ---------- Rate limiting ----------
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        // 100 req/min global por IP
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
            RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 100,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                }));

        // 20 req/min estricto para /api/auth/login
        options.AddPolicy("auth-login", http =>
            RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                }));
    });

    // ---------- YARP ----------
    builder.Services
        .AddReverseProxy()
        .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

    // ---------- Health checks agregados ----------
    var interviewApiUrl = builder.Configuration["Downstream:InterviewApi"] ?? "http://interview-api:8080";
    var qdrantUrl = builder.Configuration["Downstream:Qdrant"] ?? "http://qdrant:6333";
    var ollamaUrl = builder.Configuration["Downstream:Ollama"] ?? "http://ollama:11434";
    var rabbitConn = builder.Configuration["Downstream:RabbitMq"] ?? "amqp://guest:guest@rabbitmq:5672/";
    var sqlConn = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? "Server=sqlserver;Database=UsersDB;User Id=sa;Password=Your_password123;TrustServerCertificate=True;Encrypt=False;";

    // El proveedor de LLM se decide en el backend (Llm:Provider); el gateway lo
    // lee solo para no vigilar un Ollama que en modo solo-API no existe.
    var proveedorLlm = (builder.Configuration["Llm:Provider"] ?? string.Empty).Trim().ToLowerInvariant();
    var usaLlmLocal = proveedorLlm is "ollama" or "hybrid" or "hibrido";

    var healthChecks = builder.Services.AddHealthChecks()
        .AddUrlGroup(new Uri($"{interviewApiUrl}/health"), name: "interview-api", tags: new[] { "downstream" })
        .AddUrlGroup(new Uri($"{qdrantUrl}/readyz"), name: "qdrant", tags: new[] { "downstream" });

    if (usaLlmLocal)
    {
        healthChecks.AddUrlGroup(new Uri($"{ollamaUrl}/api/tags"), name: "ollama", tags: new[] { "downstream" });
    }

    healthChecks
        .AddSqlServer(sqlConn, name: "sqlserver", tags: new[] { "downstream" })
        .AddRabbitMQ(rabbitConnectionString: rabbitConn, name: "rabbitmq", tags: new[] { "downstream" });

    // ---------- Swagger placeholder agregado ----------
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
        {
            Title = "Interview Simulator — API Gateway",
            Version = "v1",
            Description = "Gateway YARP. Documentación downstream: /swagger/interview-api"
        });
    });

    var app = builder.Build();

    // ---------- Pipeline ----------
    app.UseSerilogRequestLogging();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI(c =>
        {
            c.SwaggerEndpoint("/swagger/v1/swagger.json", "Gateway v1");
            c.SwaggerEndpoint($"{interviewApiUrl}/swagger/v1/swagger.json", "interview-api v1");
        });
    }

    app.UseCors("AllowFrontend");
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();

    // Health checks
    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
    });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = h => h.Tags.Contains("downstream"),
        ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
    });
    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
        Predicate = _ => false
    });

    // YARP: auth obligatoria en rutas protegidas, login con rate limit estricto
    app.MapReverseProxy();

    Log.Information("API Gateway iniciado en {Urls}", string.Join(",", app.Urls));
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "API Gateway falló al iniciar");
}
finally
{
    Log.CloseAndFlush();
}
