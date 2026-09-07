using System.Text;
using FluentValidation;
using FluentValidation.AspNetCore;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Interview_Base.Data;
using InterviewSimulator.Voz.Core;
using InterviewSimulator.Voz.Core.Interfaces;
using Interview_Base.Helpers;
using Interview_Base.Repositories;
using Interview_Base.Repositories.Interfaces;
using Interview_Base.Services;
using Interview_Base.Services.Interfaces;
using Interview_Base.Services.Seeding;
using Interview_Base.Validators;

namespace Interview_Base.Extensions;

// Proveedor de LLM que atiende la interfaz IChatClient.
public enum ProveedorLlm
{
    // Solo la API de Anthropic. Predeterminado: es el único que funciona sin GPU.
    Claude,
    // Solo el modelo local servido por Ollama.
    Ollama,
    // Qwen en shadow para métricas + Claude como respuesta visible.
    Hibrido
}

// Métodos de extensión para configurar servicios en Program.cs de forma limpia.
public static class ServiceExtensions
{
    // Lee Llm:Provider (env var Llm__Provider). Tolera mayúsculas y espacios.
    // Un valor desconocido cae a Claude a propósito: es el modo que arranca en
    // cualquier máquina, con o sin GPU, así que un dedazo degrada a algo que
    // funciona en vez de tumbar el stack entero.
    public static ProveedorLlm ResolverProveedorLlm(IConfiguration config)
        => (config["Llm:Provider"] ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "ollama" => ProveedorLlm.Ollama,
            "hybrid" or "hibrido" => ProveedorLlm.Hibrido,
            _ => ProveedorLlm.Claude
        };

    // true cuando el proveedor configurado necesita que Ollama esté vivo.
    public static bool UsaLlmLocal(IConfiguration config)
        => ResolverProveedorLlm(config) != ProveedorLlm.Claude;

    // Registra DbContext con la cadena de conexión de appsettings
    public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<UsersDbContext>(options =>
            options.UseSqlServer(config.GetConnectionString("DefaultConnection"),
                sqlOptions => sqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 3,
                    maxRetryDelay: TimeSpan.FromSeconds(5),
                    errorNumbersToAdd: null)));
        return services;
    }

    //Registra repositorios y servicios en el contenedor DI
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        // Repositories
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();

        // Services
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<ITechnologyService, TechnologyService>();

        // Seeders (Fase 1 — catálogo de perfiles de TI)
        services.AddHostedService<ITProfileSeederHostedService>();

        // Helpers
        services.AddSingleton<JwtHelper>();

        return services;
    }

    //Configura autenticación JWT Bearer
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration config)
    {
        var secret = config["JwtSettings:Secret"]!;
        var issuer = config["JwtSettings:Issuer"]!;
        var audience = config["JwtSettings:Audience"]!;
        var key = Encoding.UTF8.GetBytes(secret);

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = false; // Development
            options.SaveToken = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(key),
                ValidateIssuer = true,
                ValidIssuer = issuer,
                ValidateAudience = true,
                ValidAudience = audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };
        });

        return services;
    }

    //Configura Swagger con soporte para Bearer Token
    public static IServiceCollection AddSwaggerDocumentation(this IServiceCollection services)
    {
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "UsersAPI",
                Version = "v1",
                Description = "API RESTful para gestión de usuarios con autenticación JWT",
                Contact = new OpenApiContact
                {
                    Name = "Soporte",
                    Email = "soporte@usersapi.com"
                }
            });

            // Botón Authorize en Swagger
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "Bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Ingrese el token JWT. Ejemplo: eyJhbGciOiJIUzI1NiIs..."
            });

            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference
                        {
                            Type = ReferenceType.SecurityScheme,
                            Id = "Bearer"
                        }
                    },
                    Array.Empty<string>()
                }
            });
        });

        return services;
    }

    //Registra validadores de FluentValidation
    public static IServiceCollection AddValidators(this IServiceCollection services)
    {
        services.AddFluentValidationAutoValidation();
        services.AddFluentValidationClientsideAdapters();
        services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();
        return services;
    }

    // Registra servicios de entrevistas con IA (Ollama, Qdrant, behavioral, sesiones)
    public static IServiceCollection AddInterviewServices(this IServiceCollection services, IConfiguration config)
    {
        // DbContext de solo lectura para preguntas behavioral del Scraping_module
        var scrapingConn = config.GetConnectionString("ScrapingConnection");
        if (!string.IsNullOrWhiteSpace(scrapingConn))
        {
            services.AddDbContext<ScrapingReadDbContext>(options =>
                options.UseSqlServer(scrapingConn,
                    sqlOptions => sqlOptions.EnableRetryOnFailure(
                        maxRetryCount: 3,
                        maxRetryDelay: TimeSpan.FromSeconds(5),
                        errorNumbersToAdd: null))
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));
        }

        // Cliente HTTP para Ollama (LLM local). Registrado como concreto: la
        // interfaz IChatClient la satisface HybridChatClient (más abajo).
        services.AddHttpClient<OllamaClient>(client =>
        {
            var baseUrl = config["Ollama:BaseUrl"] ?? "http://localhost:11434";
            client.BaseAddress = new Uri(baseUrl);
            var timeout = int.TryParse(config["Ollama:TimeoutSeconds"], out var t) ? t : 120;
            client.Timeout = TimeSpan.FromSeconds(timeout);
        });

        // Cliente HTTP para Anthropic (Claude). Misma idea: concreto, lo
        // multiplexa HybridChatClient.
        services.AddHttpClient<ClaudeClient>(client =>
        {
            var baseUrl = config["Claude:BaseUrl"] ?? "https://api.anthropic.com";
            client.BaseAddress = new Uri(baseUrl);
            // Default subido de 60 a 300 s: la evaluación enriquecida con
            // MaxTokens=8192 puede tardar 90-180 s en generarse completa.
            var timeout = int.TryParse(config["Claude:TimeoutSeconds"], out var t) ? t : 300;
            client.Timeout = TimeSpan.FromSeconds(timeout);
        });

        // Cliente HTTP para Qdrant (búsqueda vectorial)
        services.AddHttpClient<IQdrantSearchClient, QdrantSearchClient>(client =>
        {
            var baseUrl = config["Qdrant:BaseUrl"] ?? "http://localhost:6333";
            client.BaseAddress = new Uri(baseUrl);
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        // Logger persistente de respuestas Qwen "shadow" (singleton: comparte
        // semáforo de escritura entre todas las sesiones).
        services.AddSingleton<ShadowLogger>();

        // Chat client efectivo que consume el resto del backend. El proveedor
        // se elige por configuración (Llm:Provider / env var Llm__Provider):
        //
        //   claude  → solo la API de Anthropic. Único modo que funciona en una
        //             máquina sin GPU, y el predeterminado.
        //   hybrid  → orquesta Qwen (shadow para métricas) + Claude (respuesta
        //             visible). Requiere Ollama con GPU.
        //   ollama  → solo el LLM local.
        //
        // OJO: se registra por FACTORY, no por tipo. OllamaClient y ClaudeClient
        // se registran arriba vía AddHttpClient, que no publica un HttpClient
        // suelto en el contenedor; un AddScoped<IChatClient, ClaudeClient>()
        // fallaría al resolver por no poder construir su HttpClient tipado.
        switch (ResolverProveedorLlm(config))
        {
            case ProveedorLlm.Ollama:
                services.AddScoped<IChatClient>(sp => sp.GetRequiredService<OllamaClient>());
                break;
            case ProveedorLlm.Hibrido:
                services.AddScoped<IChatClient, HybridChatClient>();
                break;
            default:
                services.AddScoped<IChatClient>(sp => sp.GetRequiredService<ClaudeClient>());
                break;
        }

        // Catálogo de voces del módulo MS4. Vive aquí porque la persona del
        // entrevistador (nombre + género + voz) se sortea al configurar la
        // sesión, que es quien manda el prompt. El servicio de voz queda sin
        // estado: solo recibe "sintetiza esto con la voz N".
        services.AddSingleton<ICatalogoVoces>(_ => new CatalogoVocesSupertonic());

        // Servicios scoped
        services.AddScoped<IBehavioralQuestionProvider, BehavioralQuestionProvider>();
        services.AddScoped<IInterviewSessionStore, InterviewSessionStore>();
        services.AddScoped<IChunkReranker, LlmReranker>();
        services.AddSingleton<IMisconductDetector, MisconductDetector>();
        services.AddScoped<IInterviewService, InterviewService>();

        return services;
    }

    //onfigura CORS permisivo para desarrollo
    // NOTA: en la infraestructura unificada el CORS lo maneja el API Gateway
    // (YARP). Este método se conserva para el modo standalone (sin gateway).
    public static IServiceCollection AddCorsPolicy(this IServiceCollection services)
    {
        services.AddCors(options =>
        {
            options.AddPolicy("AllowAll", builder =>
            {
                builder.AllowAnyOrigin()
                       .AllowAnyMethod()
                       .AllowAnyHeader();
            });
        });
        return services;
    }

    // Registra MassTransit con RabbitMQ para publicar eventos de dominio
    // (EntrevistaIniciada, RespuestaRecibida, SesionFinalizada).
    // Si no se configura RabbitMq:Host, el método se convierte en no-op
    // para permitir ejecución local sin broker.
    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration config)
    {
        var host = config["RabbitMq:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            // Modo dev sin broker: registramos un IPublishEndpoint stub
            // para que el InterviewService pueda inyectarlo sin fallar.
            services.AddSingleton<IPublishEndpoint, NullPublishEndpoint>();
            return services;
        }

        var port = ushort.TryParse(config["RabbitMq:Port"], out var p) ? p : (ushort)5672;
        var user = config["RabbitMq:Username"] ?? "guest";
        var pass = config["RabbitMq:Password"] ?? "guest";
        var vhost = config["RabbitMq:VirtualHost"] ?? "/";

        services.AddMassTransit(x =>
        {
            x.SetKebabCaseEndpointNameFormatter();

            x.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(host, port, vhost, h =>
                {
                    h.Username(user);
                    h.Password(pass);
                });
                cfg.ConfigureEndpoints(ctx);
            });
        });

        return services;
    }

    // Health checks agregados para el endpoint /health del backend.
    // El API Gateway consulta este endpoint para verificar liveness/readiness.
    public static IServiceCollection AddHealthChecksConfigured(this IServiceCollection services, IConfiguration config)
    {
        var healthBuilder = services.AddHealthChecks();

        var defaultConn = config.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(defaultConn))
        {
            healthBuilder.AddSqlServer(defaultConn, name: "sqlserver-users", tags: new[] { "ready" });
        }

        // Solo se vigila Ollama cuando el proveedor configurado lo usa. Sin esta
        // guarda, en modo solo-API /health responde 503 permanentemente: el
        // healthcheck del contenedor falla, interview-api queda unhealthy y
        // api-gateway (que depende de service_healthy) nunca arranca.
        var ollamaUrl = config["Ollama:BaseUrl"];
        if (!string.IsNullOrWhiteSpace(ollamaUrl) && UsaLlmLocal(config))
        {
            healthBuilder.AddUrlGroup(new Uri($"{ollamaUrl.TrimEnd('/')}/api/tags"),
                name: "ollama", tags: new[] { "ready" });
        }

        var qdrantUrl = config["Qdrant:BaseUrl"];
        if (!string.IsNullOrWhiteSpace(qdrantUrl))
        {
            healthBuilder.AddUrlGroup(new Uri($"{qdrantUrl.TrimEnd('/')}/readyz"),
                name: "qdrant", tags: new[] { "ready" });
        }

        var rabbitHost = config["RabbitMq:Host"];
        if (!string.IsNullOrWhiteSpace(rabbitHost))
        {
            var user = config["RabbitMq:Username"] ?? "guest";
            var pass = config["RabbitMq:Password"] ?? "guest";
            var port = config["RabbitMq:Port"] ?? "5672";
            var amqp = $"amqp://{user}:{pass}@{rabbitHost}:{port}/";
            healthBuilder.AddRabbitMQ(rabbitConnectionString: amqp, name: "rabbitmq", tags: new[] { "ready" });
        }

        return services;
    }
}
