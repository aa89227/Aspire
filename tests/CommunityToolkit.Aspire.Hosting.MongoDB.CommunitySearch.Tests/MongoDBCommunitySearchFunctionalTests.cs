// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Aspire.Components.Common.Tests;
using Aspire.Hosting;
using Aspire.Hosting.Utils;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit.Abstractions;

namespace CommunityToolkit.Aspire.Hosting.MongoDB.CommunitySearch.Tests;

[RequiresDocker]
public class MongoDBCommunitySearchFunctionalTests(ITestOutputHelper testOutputHelper)
{
    private const string TestDatabaseName = "testdb";
    private const string TestCollectionName = "testcollection";

    [Fact]
    public async Task VerifyMongoDBCommunityServerResource()
    {
        using var builder = TestDistributedApplicationBuilder.Create().WithTestAndResourceLogging(testOutputHelper);

        var mongo = builder.AddMongoDBCommunityServer("mongo");

        using var app = builder.Build();

        await app.StartAsync();

        var rns = app.Services.GetRequiredService<ResourceNotificationService>();

        await rns.WaitForResourceHealthyAsync(mongo.Resource.Name, default);

        var connectionString = await mongo.Resource.ConnectionStringExpression.GetValueAsync(default);

        var client = new MongoClient(connectionString);
        var database = client.GetDatabase(TestDatabaseName);
        var collection = database.GetCollection<BsonDocument>(TestCollectionName);

        var document = new BsonDocument { { "name", "test" }, { "value", 42 } };
        await collection.InsertOneAsync(document);

        var result = await collection.Find(new BsonDocument()).FirstOrDefaultAsync();
        Assert.NotNull(result);
        Assert.Equal("test", result["name"].AsString);
        Assert.Equal(42, result["value"].AsInt32);
    }

    [Fact]
    public async Task VerifyMongoDBCommunityDatabaseResource()
    {
        using var builder = TestDistributedApplicationBuilder.Create().WithTestAndResourceLogging(testOutputHelper);

        var mongo = builder.AddMongoDBCommunityServer("mongo");
        var db = mongo.AddDatabase("mydb", TestDatabaseName);

        using var app = builder.Build();

        await app.StartAsync();

        var rns = app.Services.GetRequiredService<ResourceNotificationService>();

        await rns.WaitForResourceHealthyAsync(mongo.Resource.Name, default);

        var connectionString = await db.Resource.ConnectionStringExpression.GetValueAsync(default);

        Assert.Contains(TestDatabaseName, connectionString);

        var client = new MongoClient(connectionString);
        var database = client.GetDatabase(TestDatabaseName);
        var collection = database.GetCollection<BsonDocument>(TestCollectionName);

        var document = new BsonDocument { { "name", "database-test" }, { "value", 100 } };
        await collection.InsertOneAsync(document);

        var result = await collection.Find(new BsonDocument()).FirstOrDefaultAsync();
        Assert.NotNull(result);
        Assert.Equal("database-test", result["name"].AsString);
        Assert.Equal(100, result["value"].AsInt32);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithDataShouldPersistStateBetweenUsages(bool useVolume)
    {
        string? volumeName = null;
        string? bindMountPath = null;

        try
        {
            using var builder1 = TestDistributedApplicationBuilder.Create().WithTestAndResourceLogging(testOutputHelper);
            var mongo1 = builder1.AddMongoDBCommunityServer("mongo");

            if (useVolume)
            {
                volumeName = VolumeNameGenerator.Generate(mongo1, nameof(WithDataShouldPersistStateBetweenUsages));
                DockerUtils.AttemptDeleteDockerVolume(volumeName, throwOnFailure: true);
                mongo1.WithDataVolume(volumeName);
            }
            else
            {
                bindMountPath = Directory.CreateTempSubdirectory().FullName;

                if (!OperatingSystem.IsWindows())
                {
                    const UnixFileMode OwnershipPermissions =
                       UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                       UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
                       UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

                    File.SetUnixFileMode(bindMountPath, OwnershipPermissions);
                }

                mongo1.WithDataBindMount(bindMountPath);
            }

            using (var app = builder1.Build())
            {
                await app.StartAsync();

                var rns = app.Services.GetRequiredService<ResourceNotificationService>();
                await rns.WaitForResourceHealthyAsync(mongo1.Resource.Name, default);

                try
                {
                    var connectionString = await mongo1.Resource.ConnectionStringExpression.GetValueAsync(default);
                    var client = new MongoClient(connectionString);
                    var database = client.GetDatabase(TestDatabaseName);
                    var collection = database.GetCollection<BsonDocument>(TestCollectionName);

                    var document = new BsonDocument { { "name", "persistent" }, { "value", 999 } };
                    await collection.InsertOneAsync(document);
                }
                finally
                {
                    await app.StopAsync();
                }
            }

            using var builder2 = TestDistributedApplicationBuilder.Create().WithTestAndResourceLogging(testOutputHelper);
            var mongo2 = builder2.AddMongoDBCommunityServer("mongo");

            if (useVolume)
            {
                mongo2.WithDataVolume(volumeName);
            }
            else
            {
                mongo2.WithDataBindMount(bindMountPath!);
            }

            using (var app = builder2.Build())
            {
                await app.StartAsync();

                var rns = app.Services.GetRequiredService<ResourceNotificationService>();
                await rns.WaitForResourceHealthyAsync(mongo2.Resource.Name, default);

                try
                {
                    var connectionString = await mongo2.Resource.ConnectionStringExpression.GetValueAsync(default);
                    var client = new MongoClient(connectionString);
                    var database = client.GetDatabase(TestDatabaseName);
                    var collection = database.GetCollection<BsonDocument>(TestCollectionName);

                    var result = await collection.Find(new BsonDocument { { "name", "persistent" } }).FirstOrDefaultAsync();
                    Assert.NotNull(result);
                    Assert.Equal("persistent", result["name"].AsString);
                    Assert.Equal(999, result["value"].AsInt32);
                }
                finally
                {
                    await app.StopAsync();
                }
            }
        }
        finally
        {
            if (volumeName is not null)
            {
                DockerUtils.AttemptDeleteDockerVolume(volumeName);
            }

            if (bindMountPath is not null)
            {
                try
                {
                    Directory.Delete(bindMountPath, recursive: true);
                }
                catch
                {
                    // Don't fail test if we can't clean the temporary folder
                }
            }
        }
    }

    [Fact]
    public async Task VerifyWaitForMongoDBCommunityServerBlocksDependentResources()
    {
        var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var builder = TestDistributedApplicationBuilder.Create().WithTestAndResourceLogging(testOutputHelper);

        var healthCheckTcs = new TaskCompletionSource<HealthCheckResult>();
        builder.Services.AddHealthChecks().AddAsyncCheck("blocking_check", () =>
        {
            return healthCheckTcs.Task;
        });

        var resource = builder.AddMongoDBCommunityServer("resource")
                              .WithHealthCheck("blocking_check");

        var dependentResource = builder.AddContainer("nginx", "mcr.microsoft.com/cbl-mariner/base/nginx", "1.22")
                                       .WaitFor(resource);

        using var app = builder.Build();

        var pendingStart = app.StartAsync(cts.Token);

        var rns = app.Services.GetRequiredService<ResourceNotificationService>();

        await rns.WaitForResourceAsync(resource.Resource.Name, KnownResourceStates.Running, cts.Token);

        await rns.WaitForResourceAsync(dependentResource.Resource.Name, KnownResourceStates.Waiting, cts.Token);

        healthCheckTcs.SetResult(HealthCheckResult.Healthy());

        await rns.WaitForResourceHealthyAsync(resource.Resource.Name, cts.Token);

        await rns.WaitForResourceAsync(dependentResource.Resource.Name, KnownResourceStates.Running, cts.Token);

        await pendingStart;

        await app.StopAsync();
    }

    [Fact]
    public async Task VerifyMongoDBCommunitySearchResource()
    {
        using var builder = TestDistributedApplicationBuilder.Create().WithTestAndResourceLogging(testOutputHelper);

        var mongo = builder.AddMongoDBCommunityServer("mongo")
            .WithCommunitySearch();

        using var app = builder.Build();

        await app.StartAsync();

        var rns = app.Services.GetRequiredService<ResourceNotificationService>();

        await rns.WaitForResourceHealthyAsync(mongo.Resource.Name, default);

        var connectionString = await mongo.Resource.ConnectionStringExpression.GetValueAsync(default);

        var client = new MongoClient(connectionString);

        // Verify replica set is initialized and has a primary
        var adminDb = client.GetDatabase("admin");
        var statusCommand = new BsonDocument("replSetGetStatus", 1);
        var status = await adminDb.RunCommandAsync<BsonDocument>(statusCommand);

        var members = status["members"].AsBsonArray;
        var hasPrimary = members.Any(m => m["stateStr"].AsString == "PRIMARY");

        Assert.True(hasPrimary, "Replica set should have a PRIMARY member");
    }

    [Fact(Skip = "Requires MongoDB authentication configuration. See README for setup instructions.")]
    public async Task VerifyMongotContainerIsRunning()
    {
        using var builder = TestDistributedApplicationBuilder.Create().WithTestAndResourceLogging(testOutputHelper);

        var mongo = builder.AddMongoDBCommunityServer("mongo")
            .WithCommunitySearch();

        using var app = builder.Build();

        await app.StartAsync();

        var rns = app.Services.GetRequiredService<ResourceNotificationService>();

        await rns.WaitForResourceHealthyAsync(mongo.Resource.Name, default);

        // Check if mongot resource exists and is running
        var mongotResourceName = $"{mongo.Resource.Name}-mongot";

        await rns.WaitForResourceAsync(mongotResourceName, KnownResourceStates.Running, default);

        // Wait a bit for mongot service to start inside the container
        await Task.Delay(TimeSpan.FromSeconds(10));

        var connectionString = await mongo.Resource.ConnectionStringExpression.GetValueAsync(default);
        var client = new MongoClient(connectionString);
        var adminDb = client.GetDatabase("admin");

        // Check MongoDB server parameters to verify mongotHost is set
        var getParameterCommand = new BsonDocument("getParameter", 1)
        {
            { "mongotHost", 1 }
        };

        var parameters = await adminDb.RunCommandAsync<BsonDocument>(getParameterCommand);

        Assert.True(parameters.Contains("mongotHost"), "MongoDB should have mongotHost parameter configured");

        var mongotHost = parameters["mongotHost"].AsString;
        testOutputHelper.WriteLine($"mongotHost parameter: {mongotHost}");

        Assert.NotEmpty(mongotHost);
        Assert.Contains("mongot", mongotHost);

        // Try to create mongot user manually for testing
        try
        {
            var createUserCommand = new BsonDocument
            {
                { "createUser", "mongotUser" },
                { "pwd", "testpassword" },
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

            await adminDb.RunCommandAsync<BsonDocument>(createUserCommand);
            testOutputHelper.WriteLine("mongotUser created successfully");
        }
        catch (Exception ex)
        {
            testOutputHelper.WriteLine($"Failed to create mongotUser: {ex.Message}");
        }

        // Check if mongot user was created
        var usersInfo = new BsonDocument("usersInfo", "mongotUser");
        var usersResult = await adminDb.RunCommandAsync<BsonDocument>(usersInfo);
        testOutputHelper.WriteLine($"mongotUser info: {usersResult.ToJson()}");
    }

    [Fact(Skip = "Requires MongoDB authentication configuration. See README for setup instructions.")]
    public async Task VerifySearchAggregationWithoutIndex()
    {
        using var builder = TestDistributedApplicationBuilder.Create().WithTestAndResourceLogging(testOutputHelper);

        var mongo = builder.AddMongoDBCommunityServer("mongo")
            .WithCommunitySearch();

        using var app = builder.Build();

        await app.StartAsync();

        var rns = app.Services.GetRequiredService<ResourceNotificationService>();

        await rns.WaitForResourceHealthyAsync(mongo.Resource.Name, default);

        // Wait for mongot container to be ready
        var mongotResourceName = $"{mongo.Resource.Name}-mongot";
        await rns.WaitForResourceAsync(mongotResourceName, KnownResourceStates.Running, default);

        var connectionString = await mongo.Resource.ConnectionStringExpression.GetValueAsync(default);

        var client = new MongoClient(connectionString);
        var database = client.GetDatabase(TestDatabaseName);
        var collection = database.GetCollection<BsonDocument>("movies");

        // Insert test documents
        var documents = new[]
        {
            new BsonDocument { { "title", "The Shawshank Redemption" }, { "genre", "Drama" }, { "year", 1994 } },
            new BsonDocument { { "title", "The Godfather" }, { "genre", "Crime" }, { "year", 1972 } },
            new BsonDocument { { "title", "The Dark Knight" }, { "genre", "Action" }, { "year", 2008 } },
            new BsonDocument { { "title", "Forrest Gump" }, { "genre", "Drama" }, { "year", 1994 } }
        };
        await collection.InsertManyAsync(documents);

        // Try to perform $search aggregation without creating an index first
        // This will test if mongot is accepting search requests
        var pipeline = new[]
        {
            new BsonDocument("$search", new BsonDocument
            {
                { "text", new BsonDocument
                    {
                        { "query", "Godfather" },
                        { "path", "title" }
                    }
                }
            }),
            new BsonDocument("$limit", 10)
        };

        // Expect this to fail with a specific error about missing index
        var exception = await Assert.ThrowsAsync<MongoCommandException>(async () =>
        {
            await collection.Aggregate<BsonDocument>(pipeline).ToListAsync();
        });

        testOutputHelper.WriteLine($"Search aggregation error: {exception.Message}");
        testOutputHelper.WriteLine($"Error code: {exception.Code}");
        testOutputHelper.WriteLine($"Error code name: {exception.CodeName}");

        // Verify that the error is about missing search index, not about mongot being unavailable
        // This confirms mongot is working but needs index configuration
        Assert.Contains("search", exception.Message.ToLower());
    }
}
