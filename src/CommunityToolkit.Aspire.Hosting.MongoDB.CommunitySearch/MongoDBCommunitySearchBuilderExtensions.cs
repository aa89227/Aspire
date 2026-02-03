// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Publishing;
using CommunityToolkit.Aspire.Hosting.MongoDB.CommunitySearch;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Aspire.Hosting;

/// <summary>
/// Provides extension methods for adding MongoDB Community Server and Community Search resources to an <see cref="IDistributedApplicationBuilder"/>.
/// </summary>
public static class MongoDBCommunitySearchBuilderExtensions
{
    /// <summary>
    /// Adds a MongoDB Community Server resource to the application model. A container is used for local development.
    /// The server automatically initializes a replica set to support features like change streams and transactions.
    /// </summary>
    /// <param name="builder">The <see cref="IDistributedApplicationBuilder"/> to which the resource is added.</param>
    /// <param name="name">The name of the MongoDB server resource.</param>
    /// <param name="port">Optional port for the MongoDB server. If not provided, a random port will be assigned.</param>
    /// <param name="replicaSetName">The name of the replica set. Defaults to "rs0".</param>
    /// <returns>A resource builder for the newly added MongoDB Community Server resource.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="builder"/> is null.</exception>
    public static IResourceBuilder<MongoDBCommunityServerResource> AddMongoDBCommunityServer(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        int? port = null,
        string replicaSetName = "rs0")
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(name);

        var serverResource = new MongoDBCommunityServerResource(name, replicaSetName);

        string? connectionString = null;
        builder.Eventing.Subscribe<ConnectionStringAvailableEvent>(serverResource, async (_, ct) =>
        {
            connectionString = await serverResource.ConnectionStringExpression.GetValueAsync(ct)
                .ConfigureAwait(false);

            if (connectionString is null)
            {
                throw new DistributedApplicationException(
                    $"ConnectionStringAvailableEvent was published for the '{serverResource.Name}' resource but the connection string was null.");
            }
        });

        var healthCheckKey = $"{name}_check";
        builder.Services.AddHealthChecks()
            .AddTypeActivatedCheck<MongoDBCommunitySearchHealthCheck>(
                healthCheckKey,
                args: [serverResource]);

        var resourceBuilder = builder.AddResource(serverResource)
            .WithEndpoint(
                port: port,
                targetPort: MongoDBCommunityServerResource.DefaultPort,
                name: MongoDBCommunityServerResource.PrimaryEndpointName)
            .WithImage(MongoDBCommunitySearchContainerImageTags.ServerImage, MongoDBCommunitySearchContainerImageTags.ServerTag)
            .WithImageRegistry(MongoDBCommunitySearchContainerImageTags.Registry)
            .WithEntrypoint("mongod")
            .WithArgs("--replSet", replicaSetName, "--bind_ip_all")
            .WithHealthCheck(healthCheckKey);

        return resourceBuilder;
    }

    /// <summary>
    /// Adds MongoDB Community Search (mongot) to an existing MongoDB Community Server resource.
    /// This enables full-text search and vector search capabilities via $search and $vectorSearch aggregation stages.
    /// </summary>
    /// <param name="builder">The resource builder for the MongoDB Community Server.</param>
    /// <param name="configureMongot">Optional action to configure the mongot resource builder.</param>
    /// <param name="mongotName">Optional name for the mongot resource. Defaults to "{serverName}-mongot".</param>
    /// <returns>The <see cref="IResourceBuilder{T}"/> for the MongoDB Community Server resource.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="builder"/> is null.</exception>
    public static IResourceBuilder<MongoDBCommunityServerResource> WithCommunitySearch(
        this IResourceBuilder<MongoDBCommunityServerResource> builder,
        Action<IResourceBuilder<MongotResource>>? configureMongot = null,
        string? mongotName = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        mongotName ??= $"{builder.Resource.Name}-mongot";

        var mongotResource = new MongotResource(mongotName, builder.Resource);
        builder.Resource.IsCommunitySearchEnabled = true;
        builder.Resource.MongotResource = mongotResource;

        // Generate mongot password
        var mongotPassword = Guid.NewGuid().ToString("N");

        // Subscribe to ConnectionStringAvailableEvent to create mongot user
        builder.ApplicationBuilder.Eventing.Subscribe<ConnectionStringAvailableEvent>(builder.Resource, async (@event, ct) =>
        {
            await CreateMongotUserAsync(builder.Resource, mongotPassword, ct);
        });

        // Create temporary directory for mongot configuration files
        var configDir = Path.Combine(Path.GetTempPath(), $"mongot-config-{mongotName}");
        Directory.CreateDirectory(configDir);

        // Create password file with restricted permissions (600)
        var passwordFilePath = Path.Combine(configDir, "passwordFile");
        File.WriteAllText(passwordFilePath, mongotPassword);

        // Set file permissions to 600 (owner read/write only)
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(passwordFilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        // Create mongot configuration file
        var configFilePath = Path.Combine(configDir, "config.yml");
        var configContent = $$"""
            syncSource:
              replicaSet:
                hostAndPort: "{{builder.Resource.Name}}:{{MongoDBCommunityServerResource.DefaultPort}}"
                username: mongotUser
                passwordFile: "/etc/mongot/secrets/passwordFile"
                tls: false
            storage:
              dataPath: "/var/lib/mongot"
            server:
              grpc:
                address: "0.0.0.0:{{MongotResource.DefaultPort}}"
                tls:
                  mode: "disabled"
            metrics:
              enabled: true
              address: "0.0.0.0:9946"
            healthCheck:
              address: "0.0.0.0:8080"
            logging:
              verbosity: INFO
            """;
        File.WriteAllText(configFilePath, configContent);

        var mongotBuilder = builder.ApplicationBuilder.AddResource(mongotResource)
            .WithEndpoint(
                targetPort: MongotResource.DefaultPort,
                name: MongotResource.PrimaryEndpointName)
            .WithImage(MongoDBCommunitySearchContainerImageTags.MongotImage, MongoDBCommunitySearchContainerImageTags.MongotTag)
            .WithImageRegistry(MongoDBCommunitySearchContainerImageTags.Registry)
            .WithBindMount(passwordFilePath, "/etc/mongot/secrets/passwordFile", isReadOnly: true)
            .WithBindMount(configFilePath, "/mongot-community/config.default.yml", isReadOnly: true)
            .WaitFor(builder);

        configureMongot?.Invoke(mongotBuilder);

        // Add mongotHost parameter to MongoDB server
        builder.WithArgs("--setParameter", $"mongotHost={mongotName}:{MongotResource.DefaultPort}");

        return builder;
    }

    private static async Task CreateMongotUserAsync(MongoDBCommunityServerResource resource, string password, CancellationToken cancellationToken)
    {
        try
        {
            var connectionString = await resource.ConnectionStringExpression.GetValueAsync(cancellationToken);
            if (string.IsNullOrEmpty(connectionString))
            {
                return;
            }

            // Remove replicaSet parameter for admin operations
            var adminConnectionString = connectionString.Replace($"replicaSet={resource.ReplicaSetName}&", "");

            var client = new MongoClient(adminConnectionString);
            var adminDb = client.GetDatabase("admin");

            // Check if user already exists
            var usersInfo = new BsonDocument("usersInfo", "mongotUser");
            try
            {
                var result = await adminDb.RunCommandAsync<BsonDocument>(usersInfo, cancellationToken: cancellationToken);
                if (result["users"].AsBsonArray.Count > 0)
                {
                    // User already exists
                    return;
                }
            }
            catch
            {
                // User doesn't exist, continue to create
            }

            // Create mongot user with searchCoordinator role
            var createUserCommand = new BsonDocument
            {
                { "createUser", "mongotUser" },
                { "pwd", password },
                { "roles", new BsonArray
                    {
                        new BsonDocument
                        {
                            { "role", "searchCoordinator" },
                            { "db", "admin" }
                        }
                    }
                }
            };

            await adminDb.RunCommandAsync<BsonDocument>(createUserCommand, cancellationToken: cancellationToken);
        }
        catch (Exception)
        {
            // Ignore errors during user creation - will retry on next connection
        }
    }

    /// <summary>
    /// Adds a database resource to an existing MongoDB Community Server resource.
    /// </summary>
    /// <param name="builder">The resource builder for the MongoDB Community Server.</param>
    /// <param name="name">The name of the database resource.</param>
    /// <param name="databaseName">The name of the database. Defaults to the same name as the resource if not provided.</param>
    /// <returns>A resource builder for the newly added MongoDB database resource.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="builder"/> or <paramref name="name"/> is null.</exception>
    public static IResourceBuilder<MongoDBCommunityDatabaseResource> AddDatabase(
        this IResourceBuilder<MongoDBCommunityServerResource> builder,
        [ResourceName] string name,
        string? databaseName = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(name);

        databaseName ??= name;

        builder.Resource.AddDatabase(name, databaseName);
        var databaseResource = new MongoDBCommunityDatabaseResource(name, databaseName, builder.Resource);

        return builder.ApplicationBuilder.AddResource(databaseResource)
            .WithAnnotation(new ManifestPublishingCallbackAnnotation(context => WriteMongoDBDatabaseToManifest(context, databaseResource)));
    }

    /// <summary>
    /// Adds a bind mount for the data folder to a MongoDB Community Server container resource.
    /// </summary>
    /// <param name="builder">The resource builder for the MongoDB Community Server.</param>
    /// <param name="source">The source directory on the host to mount into the container.</param>
    /// <param name="isReadOnly">Indicates whether the bind mount should be read-only. Defaults to false.</param>
    /// <returns>The <see cref="IResourceBuilder{T}"/> for the MongoDB Community Server resource.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="builder"/> or <paramref name="source"/> is null.</exception>
    public static IResourceBuilder<MongoDBCommunityServerResource> WithDataBindMount(
        this IResourceBuilder<MongoDBCommunityServerResource> builder,
        string source,
        bool isReadOnly = false)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(source);

        return builder.WithBindMount(source, "/data/db", isReadOnly);
    }

    /// <summary>
    /// Adds a named volume for the data folder to a MongoDB Community Server container resource.
    /// </summary>
    /// <param name="builder">The resource builder for the MongoDB Community Server.</param>
    /// <param name="name">Optional name for the volume. Defaults to a generated name if not provided.</param>
    /// <param name="isReadOnly">Indicates whether the volume should be read-only. Defaults to false.</param>
    /// <returns>The <see cref="IResourceBuilder{T}"/> for the MongoDB Community Server resource.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="builder"/> is null.</exception>
    public static IResourceBuilder<MongoDBCommunityServerResource> WithDataVolume(
        this IResourceBuilder<MongoDBCommunityServerResource> builder,
        string? name = null,
        bool isReadOnly = false)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.WithVolume(name ?? VolumeNameGenerator.Generate(builder, "data"), "/data/db", isReadOnly);
    }

    private static void WriteMongoDBDatabaseToManifest(ManifestPublishingContext context, MongoDBCommunityDatabaseResource resource)
    {
        context.Writer.WriteString("type", "value.v0");
        context.WriteConnectionString(resource);
    }
}
