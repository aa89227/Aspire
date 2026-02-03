// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Aspire.Hosting.ApplicationModel;

/// <summary>
/// A resource that represents a MongoDB Community Server container.
/// </summary>
/// <param name="name">The name of the resource.</param>
/// <param name="replicaSetName">The name of the replica set. Defaults to "rs0".</param>
public class MongoDBCommunityServerResource(string name, string replicaSetName = "rs0") : ContainerResource(name), IResourceWithConnectionString
{
    internal const string PrimaryEndpointName = "tcp";
    internal const int DefaultPort = 27017;

    private EndpointReference? _primaryEndpoint;

    /// <summary>
    /// Gets the name of the replica set.
    /// </summary>
    public string ReplicaSetName { get; } = ThrowIfNull(replicaSetName);

    /// <summary>
    /// Gets whether Community Search (mongot) is enabled for this server.
    /// </summary>
    internal bool IsCommunitySearchEnabled { get; set; }

    /// <summary>
    /// Gets the associated mongot resource if Community Search is enabled.
    /// </summary>
    internal MongotResource? MongotResource { get; set; }

    /// <summary>
    /// Gets or sets whether the replica set has been initialized.
    /// </summary>
    internal bool IsReplicaSetInitialized { get; set; }

    /// <summary>
    /// Gets the primary endpoint for the MongoDB server.
    /// </summary>
    public EndpointReference PrimaryEndpoint => _primaryEndpoint ??= new(this, PrimaryEndpointName);

    /// <summary>
    /// Gets the connection string expression for the MongoDB server.
    /// Format: mongodb://{host}:{port}/?replicaSet={replicaSetName}&amp;directConnection=true
    /// </summary>
    public ReferenceExpression ConnectionStringExpression =>
        ReferenceExpression.Create(
            $"mongodb://{PrimaryEndpoint.Property(EndpointProperty.Host)}:{PrimaryEndpoint.Property(EndpointProperty.Port)}/?replicaSet={ReplicaSetName}&directConnection=true");

    IEnumerable<KeyValuePair<string, ReferenceExpression>> IResourceWithConnectionString.GetConnectionProperties()
    {
        yield return new("Host", ReferenceExpression.Create($"{PrimaryEndpoint.Property(EndpointProperty.Host)}"));
        yield return new("Port", ReferenceExpression.Create($"{PrimaryEndpoint.Property(EndpointProperty.Port)}"));
        yield return new("ReplicaSet", ReferenceExpression.Create($"{ReplicaSetName}"));
    }

    private readonly Dictionary<string, MongoDBCommunityDatabaseResource> _databases = [];

    /// <summary>
    /// Adds a database to this MongoDB server.
    /// </summary>
    internal void AddDatabase(string resourceName, string databaseName)
    {
        ThrowIfNull(resourceName);
        ThrowIfNull(databaseName);
        _databases.TryAdd(resourceName, new MongoDBCommunityDatabaseResource(resourceName, databaseName, this));
    }

    /// <summary>
    /// Gets all databases associated with this server.
    /// </summary>
    internal IEnumerable<MongoDBCommunityDatabaseResource> Databases => _databases.Values;

    private static T ThrowIfNull<T>([NotNull] T? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
        => argument ?? throw new ArgumentNullException(paramName);
}
