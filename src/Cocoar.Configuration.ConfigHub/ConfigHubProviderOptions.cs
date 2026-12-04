using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cocoar.Configuration.Providers.Abstractions;

namespace Cocoar.Configuration.ConfigHub;

/// <summary>
/// Connection-level options for the ConfigHub configuration provider.
/// </summary>
public sealed class ConfigHubProviderOptions : IProviderConfiguration
{
    // A handler cannot be serialized into the provider key, so each instance gets a stable id instead.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<HttpMessageHandler, string> HandlerIds = new();

    private static readonly JsonSerializerOptions ProviderKeyOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        PropertyNamingPolicy = null,
        WriteIndented = false,
    };

    /// <summary>
    /// Optional interval for a conditional HTTP poll that runs alongside SSE as a safety net.
    /// </summary>
    public TimeSpan? FallbackPollInterval { get; }

    /// <summary>
    /// Optional maximum time without an SSE line before the connection is re-established.
    /// ConfigHub sends keep-alive comments, so this may safely be longer than its keep-alive interval.
    /// </summary>
    public TimeSpan? SseReadIdleTimeout { get; }

    /// <summary>
    /// Optional caller-owned handler used by the provider's HTTP client.
    /// </summary>
    [JsonIgnore]
    public HttpMessageHandler? Handler { get; }

    /// <summary>
    /// The name of this process for ConfigHub, sent as <c>ConfigHub-Instance</c> so ConfigHub can tell
    /// the instances of one access apart. Null: not sent.
    /// </summary>
    public string? Instance { get; }

    /// <summary>The release this process runs, sent as <c>ConfigHub-Client-Version</c>. Null: not sent.</summary>
    public string? ClientVersion { get; }

    /// <summary>
    /// Creates connection-level options for ConfigHub delivery.
    /// </summary>
    /// <param name="fallbackPollInterval">Optional interval for conditional safety-net polling.</param>
    /// <param name="sseReadIdleTimeout">Optional maximum idle time before reconnecting the SSE stream.</param>
    /// <param name="handler">Optional caller-owned HTTP handler. The provider does not dispose it.</param>
    /// <param name="instance">
    /// Name of this process (at most 100 characters), e.g. a pod name. Null uses the machine name;
    /// an empty string sends none.
    /// </param>
    /// <param name="clientVersion">
    /// Release of this process (at most 80 characters). Null uses the entry assembly's version, as schema
    /// registration does; an empty string sends none.
    /// </param>
    public ConfigHubProviderOptions(
        TimeSpan? fallbackPollInterval = null,
        TimeSpan? sseReadIdleTimeout = null,
        HttpMessageHandler? handler = null,
        string? instance = null,
        string? clientVersion = null)
    {
        ValidatePositive(fallbackPollInterval, nameof(fallbackPollInterval));
        ValidatePositive(sseReadIdleTimeout, nameof(sseReadIdleTimeout));

        FallbackPollInterval = fallbackPollInterval;
        SseReadIdleTimeout = sseReadIdleTimeout;
        Handler = handler;
        Instance = instance is null ? Default(MachineName(), MaxInstanceLength) : Explicit(instance, MaxInstanceLength, nameof(instance));
        ClientVersion = clientVersion is null
            ? Default(Assembly.GetEntryAssembly()?.GetName().Version?.ToString(), MaxClientVersionLength)
            : Explicit(clientVersion, MaxClientVersionLength, nameof(clientVersion));
    }

    // ConfigHub ignores longer values or ones with control characters, and HttpClient refuses non-ASCII
    // header values outright — which would fail every request over a purely informative header.
    private const int MaxInstanceLength = 100;
    private const int MaxClientVersionLength = 80;

    private static string? MachineName()
    {
        try { return Environment.MachineName; }
        catch (InvalidOperationException) { return null; }
    }

    // A default that ConfigHub would ignore is simply not sent; it must never stop the application.
    private static string? Default(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) || !IsSendable(trimmed, maxLength) ? null : trimmed;
    }

    private static string? Explicit(string value, int maxLength, string parameterName)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0) return null;
        if (!IsSendable(trimmed, maxLength))
            throw new ArgumentException($"The value must have at most {maxLength} printable ASCII characters.", parameterName);
        return trimmed;
    }

    private static bool IsSendable(string value, int maxLength) =>
        value.Length <= maxLength && value.All(c => c is >= ' ' and <= '~');

    /// <summary>
    /// Rules with the same options share one provider, and with it one SSE connection per delivery URL.
    /// A handler is part of that identity by reference: the same handler object shares, another one does not.
    /// </summary>
    public string? GenerateProviderKey()
        => Handler is null
            ? JsonSerializer.Serialize(this, ProviderKeyOptions)
            : JsonSerializer.Serialize(this, ProviderKeyOptions) + "|handler:" + HandlerIds.GetValue(Handler, static _ => Guid.NewGuid().ToString("N"));

    private static void ValidatePositive(TimeSpan? value, string parameterName)
    {
        if (value is { } interval && interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(parameterName, "The interval must be greater than zero.");
        }
    }
}
