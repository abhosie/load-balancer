using System;
using LoadBalancer.Core.Models;

namespace LoadBalancer.Core.Interfaces;

public interface IBackendView
{
    IReadOnlyList<BackendSnapshot> Backends { get; }
}

public interface IBackendProxy : IBackendView
{
    BackendEndpoint? GetNextBackend();
    void NotifyConnectionStart(string address);
    void NotifyConnectionEnd(string address);
}

/// <summary>
/// Health-check interface: mark Up/Down and record last-check time; plus viewing.
/// </summary>
public interface IBackendHealthCheck : IBackendView
{
    void MarkUp(string address);
    void MarkDown(string address);
    void Touch(string address, DateTime? utcNow = null);
}

/// <summary>
/// Admin control operations used by the Admin API, plus viewing.
/// </summary>
public interface IBackendAdmin : IBackendView
{
    void RemoveFromRotation(string address);
    void AddToRotation(string address);
}
