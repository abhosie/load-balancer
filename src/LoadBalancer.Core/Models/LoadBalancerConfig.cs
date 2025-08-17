using System.Net;
using Microsoft.Extensions.Options;

namespace LoadBalancer.Core.Models;

/// <summary>
/// Application configuration model.
/// </summary>
public class LoadBalancerConfig
{
    public string ListenAddress { get; set; } = "0.0.0.0";
    public int ListenPort { get; set; } = 8080;
    public List<string> Backends { get; set; } = new();
    public int HealthCheckSeconds { get; set; } = 5;

    // Optional lightweight admin API for runtime control (enable to toggle)
    public bool AdminEnabled { get; set; } = false;
    public string AdminListenAddress { get; set; } = "127.0.0.1";
    public int AdminPort { get; set; } = 8081;
    public string? AdminApiKey { get; set; }
    public string AdminBasePath { get; set; } = "/admin";
}

public class LoadBalancerConfigValidator : IValidateOptions<LoadBalancerConfig>
{
    public ValidateOptionsResult Validate(string? name, LoadBalancerConfig options)
    {
        if (options == null)
            return ValidateOptionsResult.Fail("Configuration is null");

        if (string.IsNullOrWhiteSpace(options.ListenAddress))
            return ValidateOptionsResult.Fail("ListenAddress is required");
        if (!IPAddress.TryParse(options.ListenAddress, out _))
            return ValidateOptionsResult.Fail($"Invalid ListenAddress: {options.ListenAddress}");

        if (options.ListenPort is < 1 or > 65535)
            return ValidateOptionsResult.Fail($"ListenPort must be between 1 and 65535 (got {options.ListenPort})");

        if (options.HealthCheckSeconds <= 0)
            return ValidateOptionsResult.Fail("HealthCheckSeconds must be > 0");

        if (options.Backends == null || options.Backends.Count == 0)
            return ValidateOptionsResult.Fail("At least one backend is required");

        foreach (var b in options.Backends)
        {
            if (string.IsNullOrWhiteSpace(b))
                return ValidateOptionsResult.Fail("Backend entries must be non-empty host:port strings");
            var parts = b.Split(':');
            if (parts.Length != 2 || !int.TryParse(parts[1], out var port) || port is < 1 or > 65535)
                return ValidateOptionsResult.Fail($"Invalid backend address: {b}");
        }

        if (string.IsNullOrWhiteSpace(options.AdminListenAddress))
            return ValidateOptionsResult.Fail("AdminListenAddress is required");
        if (!IPAddress.TryParse(options.AdminListenAddress, out _))
            return ValidateOptionsResult.Fail($"Invalid AdminListenAddress: {options.AdminListenAddress}");
        if (options.AdminPort is < 1 or > 65535)
            return ValidateOptionsResult.Fail($"AdminPort must be between 1 and 65535 (got {options.AdminPort})");

        return ValidateOptionsResult.Success;
    }
}
