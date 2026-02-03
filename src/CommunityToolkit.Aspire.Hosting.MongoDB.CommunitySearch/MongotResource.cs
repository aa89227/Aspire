// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Aspire.Hosting.ApplicationModel;

/// <summary>
/// A resource that represents a mongot (MongoDB Community Search) container.
/// </summary>
/// <param name="name">The name of the resource.</param>
/// <param name="parent">The parent MongoDB Community Server resource.</param>
public class MongotResource(string name, MongoDBCommunityServerResource parent) : ContainerResource(name)
{
    internal const string PrimaryEndpointName = "grpc";
    internal const int DefaultPort = 27028;

    private EndpointReference? _primaryEndpoint;

    /// <summary>
    /// Gets the parent MongoDB Community Server resource.
    /// </summary>
    public MongoDBCommunityServerResource Parent { get; } = ThrowIfNull(parent);

    /// <summary>
    /// Gets the primary endpoint for the mongot service.
    /// </summary>
    public EndpointReference PrimaryEndpoint => _primaryEndpoint ??= new(this, PrimaryEndpointName);

    private static T ThrowIfNull<T>([NotNull] T? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
        => argument ?? throw new ArgumentNullException(paramName);
}
