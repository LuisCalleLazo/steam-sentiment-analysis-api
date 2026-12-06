using QuestPDF.Infrastructure;
using SteamSentimentAnalysis.Context;
using SteamSentimentAnalysis.Helpers;
using SteamSentimentAnalysis.Repositories;
using SteamSentimentAnalysis.Services;
using SteamSentimentAnalysis.Services.Analysis;
using SteamSentimentAnalysis.Services.Interfaces;
using SteamSentimentAnalysis.Services.Models;
using SteamSentimentAnalysis.Services.Steam;
using SteamSentimentAnalysis.Services.Sync;

var builder = WebApplication.CreateBuilder(args);

// QuestPDF: licencia Community (gratuita para proyectos académicos, individuos y
// organizaciones con ingresos anuales inferiores a 1 M USD).
QuestPDF.Settings.License = LicenseType.Community;

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.Configure<SteamReviewsSettings>(builder.Configuration.GetSection("SteamReviews"));

// MongoDB
builder.Services.AddSingleton<MongoDbContext>();
builder.Services.AddScoped<ICommentRepository, CommentRepository>();
builder.Services.AddScoped<IGameRepository, GameRepository>();

// Análisis de relevancia y sentimiento (el modelo se carga una sola vez)
builder.Services.AddSingleton<TextSentimentModel>();
builder.Services.AddSingleton<ITextSentimentModel>(sp => sp.GetRequiredService<TextSentimentModel>());
builder.Services.AddSingleton<ReviewAnalyzer>();

// Extracción de reseñas de Steam en segundo plano
builder.Services.AddHttpClient<SteamReviewsClient>(client =>
{
  client.Timeout = Timeout.InfiniteTimeSpan; // el timeout por intento lo gestiona el cliente
  client.DefaultRequestHeaders.UserAgent.ParseAdd("SteamSentimentAnalysis/1.0");
});
// Servicio Python con los tres modelos del cuaderno ScriptModelos (léxico, TF-IDF, Transformer)
builder.Services.Configure<ModelServiceSettings>(builder.Configuration.GetSection("ModelService"));
builder.Services.AddHttpClient<ModelServiceClient>(client => client.Timeout = Timeout.InfiniteTimeSpan);
builder.Services.AddScoped<ModelAnalysisService>();

builder.Services.AddSingleton<ReviewSyncCoordinator>();
builder.Services.AddScoped<ReviewSyncService>();
builder.Services.AddHostedService<ReviewSyncWorker>();

// Services
builder.Services.AddScoped<IGameStatisticsService, GameStatisticsService>();
builder.Services.AddScoped<ISentimentAnalysis, SentimentService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddHttpClient<IGameService, GameService>();
builder.Services.AddScoped<ICommentService, CommentService>();

builder.Services.AddCors(options =>
{
  options.AddPolicy("AllowAll", policy =>
  {
    policy
      .AllowAnyOrigin()
      .AllowAnyHeader()
      .AllowAnyMethod()
      .WithExposedHeaders("Content-Disposition");
  });
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseRouting();
app.UseCors("AllowAll");

// app.UseAuthentication();
// app.UseAuthorization();

app.MapControllers();

app.UseHttpsRedirection();
app.Run();
