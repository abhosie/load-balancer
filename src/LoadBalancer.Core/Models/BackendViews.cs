using System;

namespace LoadBalancer.Core.Models;

/// <summary>
/// Immutable snapshot of a backend used for listing/monitoring.
/// Carries a <see cref="BackendEndpoint"/> to avoid repeated parsing.
/// </summary>
public readonly record struct BackendSnapshot(
	BackendEndpoint Endpoint,
	BackendState State,
	int ActiveConnections,
	DateTime LastCheck
)
{
	/// <summary>
	/// Convenience: original address string (host:port).
	/// </summary>
	public string Address => Endpoint.Address;
}

/// <summary>
/// Result of selection containing both original address and parsed endpoint.
/// </summary>
public readonly record struct BackendEndpoint(string Address, string Host, int Port);
