// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Aspire.Hosting.ApplicationModel;

/// <summary>
/// A resource that represents a MongoDB database. This is a child resource of a <see cref="MongoDBCommunityServerResource"/>.
/// </summary>
/// <param name="name">The name of the resource.</param>
/// <param name="databaseName">The name of the database.</param>
/// <param name="parent">The parent MongoDB Community Server resource.</param>
public class MongoDBCommunityDatabaseResource(string name, string databaseName, MongoDBCommunityServerResource parent)
    : Resource(ThrowIfNull(name)), IResourceWithParent<MongoDBCommunityServerResource>, IResourceWithConnectionString
{
    /// <summary>
    /// Gets the parent MongoDB Community Server resource associated with this database.
    /// </summary>
    public MongoDBCommunityServerResource Parent { get; } = ThrowIfNull(parent);

    /// <summary>
    /// Gets the name of the database.
    /// </summary>
    public string DatabaseName { get; } = ThrowIfNull(databaseName);

    /// <summary>
    /// Gets the connection string expression for the MongoDB database.
    /// Format: mongodb://{host}:{port}/{databaseName}?replicaSet={replicaSetName}&amp;directConnection=true
    /// </summary>
    public ReferenceExpression ConnectionStringExpression =>
        ReferenceExpression.Create(
            $"mongodb://{Parent.PrimaryEndpoint.Property(EndpointProperty.Host)}:{Parent.PrimaryEndpoint.Property(EndpointProperty.Port)}/{DatabaseName}?replicaSet={Parent.ReplicaSetName}&directConnection=true");

    IEnumerable<KeyValuePair<string, ReferenceExpression>> IResourceWithConnectionString.GetConnectionProperties()
    {
        yield return new("Host", ReferenceExpression.Create($"{Parent.PrimaryEndpoint.Property(EndpointProperty.Host)}"));
        yield return new("Port", ReferenceExpression.Create($"{Parent.PrimaryEndpoint.Property(EndpointProperty.Port)}"));
        yield return new("Database", ReferenceExpression.Create($"{DatabaseName}"));
        yield return new("ReplicaSet", ReferenceExpression.Create($"{Parent.ReplicaSetName}"));
    }

    private static T ThrowIfNull<T>([NotNull] T? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
        => argument ?? throw new ArgumentNullException(paramName);
}
