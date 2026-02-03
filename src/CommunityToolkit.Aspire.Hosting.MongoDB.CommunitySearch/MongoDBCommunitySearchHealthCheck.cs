// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace CommunityToolkit.Aspire.Hosting.MongoDB.CommunitySearch;

internal class MongoDBCommunitySearchHealthCheck(MongoDBCommunityServerResource resource) : IHealthCheck
{
    private readonly Lock _initLock = new();

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var connectionString = await resource.ConnectionStringExpression.GetValueAsync(cancellationToken)
                ?? throw new InvalidOperationException("Connection string is not available.");

            // Remove replicaSet parameter for initialization connection
            var initConnectionString = connectionString.Replace($"replicaSet={resource.ReplicaSetName}&", "");

            var client = new MongoClient(initConnectionString);
            var adminDb = client.GetDatabase("admin");

            var statusCommand = new BsonDocument("replSetGetStatus", 1);

            try
            {
                // Try to get replica set status
                var result = await adminDb.RunCommandAsync<BsonDocument>(statusCommand, cancellationToken: cancellationToken);

                // Check if there is a PRIMARY member
                var members = result["members"].AsBsonArray;
                var hasPrimary = members.Any(m => m["stateStr"].AsString == "PRIMARY");

                if (hasPrimary)
                {
                    resource.IsReplicaSetInitialized = true;
                    return HealthCheckResult.Healthy("MongoDB replica set has a PRIMARY member.");
                }

                return HealthCheckResult.Degraded("MongoDB replica set is initializing, no PRIMARY member yet.");
            }
            catch (MongoCommandException ex) when (ex.CodeName == "NotYetInitialized")
            {
                // Replica set not initialized, initialize it (only once per resource)
                lock (_initLock)
                {
                    if (!resource.IsReplicaSetInitialized)
                    {
                        try
                        {
                            // Use container name and internal port for replica set member
                            // The container name is the resource name
                            var memberHost = $"{resource.Name}:{MongoDBCommunityServerResource.DefaultPort}";

                            var initiateCommand = new BsonDocument
                            {
                                { "replSetInitiate", new BsonDocument
                                    {
                                        { "_id", resource.ReplicaSetName },
                                        { "members", new BsonArray
                                            {
                                                new BsonDocument
                                                {
                                                    { "_id", 0 },
                                                    { "host", memberHost }
                                                }
                                            }
                                        }
                                    }
                                }
                            };

                            adminDb.RunCommandAsync<BsonDocument>(initiateCommand, cancellationToken: cancellationToken).GetAwaiter().GetResult();
                            resource.IsReplicaSetInitialized = true;
                        }
                        catch
                        {
                            // Initialization failed, will retry on next health check
                        }
                    }
                }

                return HealthCheckResult.Degraded("MongoDB replica set is being initialized.");
            }
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("MongoDB health check failed.", ex);
        }
    }
}