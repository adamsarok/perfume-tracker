using HealthChecks.UI.Client;
using Microsoft.AspNetCore.HttpOverrides;
using OpenAI;
using OpenAI.Chat;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PerfumeTracker.Server;
using PerfumeTracker.Server.Behaviors;
using PerfumeTracker.Server.Features.Achievements;
using PerfumeTracker.Server.Features.Auth;
using PerfumeTracker.Server.Features.ChatAgent;
using PerfumeTracker.Server.Features.ChatAgent.Services;
using PerfumeTracker.Server.Features.Common;
using PerfumeTracker.Server.Features.Common.Services;
using PerfumeTracker.Server.Features.Demo;
using PerfumeTracker.Server.Features.Embedding;
using PerfumeTracker.Server.Features.Marketplace;
using PerfumeTracker.Server.Features.Missions;
using PerfumeTracker.Server.Features.Outbox;
using PerfumeTracker.Server.Features.PerfumeRatings.Services;
using PerfumeTracker.Server.Features.Perfumes.Services;
using PerfumeTracker.Server.Features.R2;
using PerfumeTracker.Server.Features.Tags;
using PerfumeTracker.Server.Features.Tags.Services;
using PerfumeTracker.Server.Features.Users;
using PerfumeTracker.Server.Features.Users.Services;
using PerfumeTracker.Server.Features.YearInReview;
using PerfumeTracker.Server.Features.WeeklyDigests;
using PerfumeTracker.Server.Middleware;
using PerfumeTracker.Server.Startup;
using System.Reflection;
using System.Text.Json.Serialization;
using static PerfumeTracker.Server.Features.Missions.ProgressMissions;
using static PerfumeTracker.Server.Features.Streaks.ProgressStreaks;

var builder = WebApplication.CreateBuilder(args);

string? conn;
var databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
// Integration tests must use their dedicated connection string, even when DATABASE_URL is inherited.
if (!builder.Environment.IsEnvironment("Test") && !string.IsNullOrWhiteSpace(databaseUrl)) {
	conn = databaseUrl;
} else {
	string db = builder.Environment.IsEnvironment("Test") ? "PerfumeTrackerTest" : "PerfumeTracker";
	conn = builder.Configuration.GetConnectionString(db);
	if (string.IsNullOrWhiteSpace(conn)) throw new ConfigEmptyException("Connection string is empty");
}

var serviceName = builder.Configuration["OpenTelemetry:ServiceName"]
	?? Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME")
	?? builder.Environment.ApplicationName;
var serviceVersion = typeof(Program).Assembly
	.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
	.InformationalVersion;
var otlpEndpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"]
	?? Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
var otlpProtocol = builder.Configuration["OpenTelemetry:OtlpProtocol"]
	?? Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_PROTOCOL");
Action<OtlpExporterOptions> configureOtlpExporter = options => {
	if (!string.IsNullOrWhiteSpace(otlpEndpoint)) {
		options.Endpoint = new Uri(otlpEndpoint);
	}

	if (TryParseOtlpProtocol(otlpProtocol, out var protocol)) {
		options.Protocol = protocol;
	}
};

builder.Logging.AddOpenTelemetry(logging => {
	logging.IncludeFormattedMessage = true;
	logging.IncludeScopes = true;
	logging.ParseStateValues = true;
	logging.SetResourceBuilder(ResourceBuilder.CreateDefault()
		.AddService(
			serviceName: serviceName,
			serviceVersion: serviceVersion,
			serviceInstanceId: Environment.MachineName)
		.AddAttributes(new Dictionary<string, object> {
			["deployment.environment.name"] = builder.Environment.EnvironmentName
		}));

	if (!string.IsNullOrWhiteSpace(otlpEndpoint)) {
		logging.AddOtlpExporter(configureOtlpExporter);
	}
});

builder.Services.AddDbContext<PerfumeTrackerContext>(opt => {
	opt.UseNpgsql(conn, o => o.UseVector());
	opt.AddInterceptors(new EntityInterceptor());
});

builder.Services.AddOpenTelemetry()
	.ConfigureResource(resource => resource
		.AddService(
			serviceName: serviceName,
			serviceVersion: serviceVersion,
			serviceInstanceId: Environment.MachineName)
		.AddAttributes(new Dictionary<string, object> {
			["deployment.environment.name"] = builder.Environment.EnvironmentName
		}))
	.WithTracing(tracing => {
		tracing
			.AddAspNetCoreInstrumentation(options => {
				options.RecordException = true;
				options.Filter = context => !context.Request.Path.StartsWithSegments("/api/health");
			})
			.AddHttpClientInstrumentation(options => {
				options.RecordException = true;
			})
			.AddEntityFrameworkCoreInstrumentation()
			.AddSource(Diagnostics.ActivitySourceName);

		if (!string.IsNullOrWhiteSpace(otlpEndpoint)) {
			tracing.AddOtlpExporter(configureOtlpExporter);
		}
	})
	.WithMetrics(metrics => {
		metrics
			.AddAspNetCoreInstrumentation()
			.AddHttpClientInstrumentation()
			.AddRuntimeInstrumentation()
			.AddMeter(Diagnostics.MeterName);

		if (!string.IsNullOrWhiteSpace(otlpEndpoint)) {
			metrics.AddOtlpExporter(configureOtlpExporter);
		}
	});

var rateLimitConfig = builder.Configuration.GetSection("RateLimits").Get<RateLimitConfiguration>();
if (rateLimitConfig != null) Startup.SetupRateLimiting(builder.Services, rateLimitConfig);
Startup.SetupAuthorizations(builder.Services, builder.Configuration);

var assembly = typeof(Program).Assembly;
builder.Services.AddMediatR(config => {
	config.LicenseKey = builder.Configuration["MediatR:LicenseKey"];
	config.RegisterServicesFromAssembly(assembly);
	config.AddOpenBehavior(typeof(ValidationBehavior<,>));
});

// Config
builder.Services.AddOptionsWithValidateOnStart<CorsConfiguration>()
	.Bind(builder.Configuration.GetSection("CORS"))
	.ValidateDataAnnotations();
builder.Services.AddOptionsWithValidateOnStart<R2Configuration>()
	.Bind(builder.Configuration.GetSection("R2"))
	.ValidateDataAnnotations();
builder.Services.AddOptionsWithValidateOnStart<SessionConfiguration>()
	.Bind(builder.Configuration.GetSection("Session"))
	.ValidateDataAnnotations();
builder.Services.AddOptionsWithValidateOnStart<RateLimitConfiguration>()
	.Bind(builder.Configuration.GetSection("RateLimits"))
	.ValidateDataAnnotations();
builder.Services.AddOptionsWithValidateOnStart<UserConfiguration>()
	.Bind(builder.Configuration.GetSection("Users"))
	.ValidateDataAnnotations();
builder.Services.AddOptions<OpenAIOptions>()
	.Bind(builder.Configuration.GetSection("OpenAI"));
builder.Services.AddOptions<ChatAgentOptions>()
	.Bind(builder.Configuration.GetSection("ChatAgent"));
builder.Services.AddOptions<WeeklyDigestOptions>().Bind(builder.Configuration.GetSection("WeeklyDigest"))
	.Validate(o => o.IsValid(), "Invalid weekly digest token or attempt limits.").ValidateOnStart();
builder.Services.AddScoped<IDigestCandidates, DigestCandidates>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantProvider, TenantProvider>();
builder.Services.AddScoped<UpdateMissionProgressHandler>();
builder.Services.AddScoped<UpdateStreakProgressHandler>();

var openAiApiKey = builder.Configuration["OpenAI:ApiKey"];
var assistantModel = builder.Configuration["OpenAI:AssistantModel"];
if (!string.IsNullOrWhiteSpace(openAiApiKey) && !string.IsNullOrWhiteSpace(assistantModel)) {
	builder.Services.AddSingleton<OpenAIClient>(_ => new OpenAIClient(openAiApiKey));
#pragma warning disable OPENAI001 // Responses API is marked experimental in OpenAI 2.13.0.
	builder.Services.AddSingleton(sp => sp.GetRequiredService<OpenAIClient>().GetResponsesClient());
	builder.Services.AddSingleton<IResponsesClient, ResponsesClientAdapter>();
#pragma warning restore OPENAI001
	builder.Services.AddSingleton<ChatClient>(_ = new ChatClient(model: assistantModel, apiKey: openAiApiKey));
	builder.Services.AddSingleton<IEncoder, Encoder>();
	builder.Services.AddScoped<IYearInReviewAi, YearInReviewAi>();
	// Following services require a valid OpenAI api key, do not start them otherwise
	builder.Services.AddHostedService<EmbeddingBackgroundService>();
	builder.Services.AddHostedService<PerfumeIdentifierBackgroundService>();
	builder.Services.AddHostedService<ParfumeurIdentifierBackgroundService>();
	builder.Services.AddHostedService<TagBackfillBackgroundService>();
	builder.Services.AddHostedService<TagNoteGroupBackfillBackgroundService>();
	builder.Services.AddHostedService<GenerateConversationTitlesBackgroundService>();
	builder.Services.AddHttpClient<IDigestModel, DigestModel>(client => {
		client.BaseAddress = new Uri("https://api.openai.com/v1/");
		client.Timeout = TimeSpan.FromMinutes(30);
	});
	builder.Services.AddScoped<WeeklyDigestAgent>();
	builder.Services.AddHostedService<WeeklyDigestBackgroundService>();
} else {
	builder.Services.AddSingleton<IEncoder, NullEncoder>();
	builder.Services.AddSingleton<IYearInReviewAi, NullYearInReviewAi>();
}

builder.Services.AddScoped<ICreateUser, CreateUser>();
builder.Services.AddScoped<ISeedUsers, SeedUsers>();
builder.Services.AddScoped<IPresignedUrlService, PresignedUrlService>();
builder.Services.AddScoped<IPerfumeRecommender, PerfumeRecommender>();
builder.Services.AddScoped<UploadImageHandler>();
builder.Services.AddScoped<IXPService, XPService>();
builder.Services.AddScoped<IUserProfileService, UserProfileService>();
builder.Services.AddScoped<IRatingService, RatingService>();
builder.Services.AddScoped<IPerfumeIdentifier, PerfumeIdentifier>();
builder.Services.AddScoped<IParfumeurIdentifier, ParfumeurIdentifier>();
builder.Services.AddScoped<ITagNoteGroupIdentifier, TagNoteGroupIdentifier>();
builder.Services.AddSingleton<ISystemPromptCache, SystemPromptCache>();
builder.Services.AddScoped<IChatAgent, ChatAgent>();
builder.Services.AddScoped<IChatAgentTools, ChatAgentTools>();
builder.Services.AddScoped<IChatSystemPromptBuilder, ChatSystemPromptBuilder>();
builder.Services.AddScoped<IUserStatsService, UserStatsService>();
builder.Services.AddCarter();

builder.Services.AddSignalR();

builder.Services.AddHealthChecks()
	.AddNpgSql(conn);

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options => {
	options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddCors(options => {
	var corsConfig = builder.Configuration.GetSection("CORS").Get<CorsConfiguration>();
	if (corsConfig?.AllowedOrigins != null && corsConfig.AllowedOrigins.Length > 0) {
		options.AddPolicy("AllowSpecificOrigin",
			policy => policy
				.WithOrigins(corsConfig.AllowedOrigins)
				.AllowAnyHeader()
				.AllowAnyMethod()
				.AllowCredentials());
	}
});

builder.Services.AddSingleton<ISideEffectQueue, SideEffectQueue>();

builder.Services.AddHostedService<SideEffectBackgroundService>();
builder.Services.AddHostedService<OutboxBackgroundService>();
builder.Services.AddHostedService<MissionBackgroundService>();
builder.Services.AddHostedService<MarketplaceOfferMatcherBackgroundService>();

builder.Services.AddHttpClient<UploadImageEndpoint>();

builder.Services.AddMemoryCache();

builder.Services.Configure<ForwardedHeadersOptions>(options => {
	options.ForwardedHeaders = ForwardedHeaders.XForwardedFor |
							  ForwardedHeaders.XForwardedProto |
							  ForwardedHeaders.XForwardedHost;
	options.KnownIPNetworks.Clear();
	options.KnownProxies.Clear();
});

var app = builder.Build();

using (var scope = app.Services.CreateScope()) {
	var dbContext = scope.ServiceProvider.GetRequiredService<PerfumeTrackerContext>();
	var seedUsers = scope.ServiceProvider.GetRequiredService<ISeedUsers>();
	await dbContext.Database.MigrateAsync();
	await SeedAchievements.SeedAchievementsAsync(dbContext);
	await SeedRoles.SeedRolesAsync(scope.ServiceProvider);
	await seedUsers.SeedAdminAsync();
	var demoUserId = await seedUsers.SeedDemoUserAsync();
	await SeedDemoData.SeedDemoDataAsync(dbContext, demoUserId.Value);
}

if (!Env.IsDevelopment) app.UseHttpsRedirection();
app.UseForwardedHeaders();
app.UseRateLimiter();
app.UseExceptionHandler();
app.UseCors("AllowSpecificOrigin");
app.UseAuthentication();
app.UseAuthorization();
app.UseSecurityHeaders();
app.MapCarter();
app.UseHealthChecks("/api/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions {
	ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});
app.MapHub<MissionProgressHub>("/api/hubs/mission-progress");
app.MapHub<ChatProgressHub>("/api/hubs/chat-progress");

await app.RunAsync();

static bool TryParseOtlpProtocol(string? value, out OtlpExportProtocol protocol) {
	protocol = default;
	if (string.IsNullOrWhiteSpace(value)) return false;

	switch (value.Trim().ToLowerInvariant()) {
		case "grpc":
			protocol = OtlpExportProtocol.Grpc;
			return true;
		case "http":
		case "http/protobuf":
		case "httpprotobuf":
			protocol = OtlpExportProtocol.HttpProtobuf;
			return true;
		default:
			return false;
	}
}

#pragma warning disable S1118 // Utility classes should not have public constructors
public partial class Program { } //for integration tests
#pragma warning restore S1118 // Utility classes should not have public constructors
