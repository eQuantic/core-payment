using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace eQuantic.Payment.Tests.Fakes;

/// <summary>
/// What a deployment gives an application: a settings file and the variables of its environment. It starts the host every
/// .NET application starts, which reads both by itself.
/// </summary>
internal sealed class Deployment : IDisposable
{
    /// <summary>The process has one environment, so the tests that start a host run one at a time.</summary>
    public const string TheEnvironment = "The environment";

    private readonly HashSet<string> _variables = [];

    /// <summary>The application's folder.</summary>
    public string Folder { get; } = Directory.CreateTempSubdirectory("equantic-payment-").FullName;

    /// <summary>All that the applications started here wrote to their logs, whatever the level.</summary>
    public Log Log { get; } = new();

    /// <summary>Writes the application's <c>appsettings.json</c>.</summary>
    public Deployment Settings(string json)
    {
        File.WriteAllText(Path.Combine(Folder, "appsettings.json"), json);
        return this;
    }

    /// <summary>Sets a variable of the environment, or takes it away with null.</summary>
    public Deployment Variable(string name, string? value)
    {
        _variables.Add(name);
        Environment.SetEnvironmentVariable(name, value);
        return this;
    }

    /// <summary>Starts the application. Every gateway it calls is <paramref name="gateway"/>, unless it is null.</summary>
    public async Task<IHost> StartAsync(Action<IServiceCollection, IConfiguration> register, HttpMessageHandler? gateway = null)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = Folder });
        builder.Logging.SetMinimumLevel(LogLevel.Trace).AddProvider(Log);
        if (gateway is not null)
        {
            builder.Services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway));
        }

        register(builder.Services, builder.Configuration);
        var host = builder.Build();
        try
        {
            await host.StartAsync();
            return host;
        }
        catch
        {
            host.Dispose();
            throw;
        }
    }

    public Task<IHost> StartAsync(Action<IServiceCollection> register, HttpMessageHandler? gateway = null)
        => StartAsync((services, _) => register(services), gateway);

    public void Dispose()
    {
        foreach (var name in _variables)
        {
            Environment.SetEnvironmentVariable(name, null);
        }

        Directory.Delete(Folder, recursive: true);
    }
}

/// <summary>A log that keeps every line.</summary>
internal sealed class Log : ILoggerProvider
{
    private readonly ConcurrentQueue<(LogLevel Level, string Text)> _lines = new();

    /// <summary>Everything written, with the exceptions.</summary>
    public string Text => string.Join('\n', _lines.Select(line => line.Text));

    public IReadOnlyList<string> Warnings => [.. _lines.Where(line => line.Level == LogLevel.Warning).Select(line => line.Text)];

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _lines);

    public void Dispose()
    {
    }

    private sealed class Logger(string category, ConcurrentQueue<(LogLevel, string)> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => lines.Enqueue((logLevel, $"{category}: {formatter(state, exception)} {exception}"));
    }
}

/// <summary>The tests that start a host, one at a time.</summary>
[CollectionDefinition(Deployment.TheEnvironment)]
public sealed class TheEnvironmentCollection;
