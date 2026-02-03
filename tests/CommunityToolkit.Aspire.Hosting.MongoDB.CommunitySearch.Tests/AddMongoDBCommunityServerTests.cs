// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using CommunityToolkit.Aspire.Testing;
using System.Net.Sockets;

namespace CommunityToolkit.Aspire.Hosting.MongoDB.CommunitySearch.Tests;

public class AddMongoDBCommunityServerTests
{
    [Fact]
    public async Task AddMongoDBCommunityServerWithDefaultsAddsAnnotationMetadata()
    {
        var appBuilder = DistributedApplication.CreateBuilder();

        var mongo = appBuilder.AddMongoDBCommunityServer("mongo");

        using var app = appBuilder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();

        var containerResource = Assert.Single(appModel.Resources.OfType<MongoDBCommunityServerResource>());
        Assert.Equal("mongo", containerResource.Name);
        Assert.Equal("rs0", containerResource.ReplicaSetName);

        var endpoints = containerResource.Annotations.OfType<EndpointAnnotation>();
        Assert.Single(endpoints);

        var primaryEndpoint = Assert.Single(endpoints, e => e.Name == MongoDBCommunityServerResource.PrimaryEndpointName);
        Assert.Equal(MongoDBCommunityServerResource.DefaultPort, primaryEndpoint.TargetPort);
        Assert.False(primaryEndpoint.IsExternal);
        Assert.Equal(MongoDBCommunityServerResource.PrimaryEndpointName, primaryEndpoint.Name);
        Assert.Null(primaryEndpoint.Port);
        Assert.Equal(ProtocolType.Tcp, primaryEndpoint.Protocol);
        Assert.Equal("tcp", primaryEndpoint.Transport);

        var containerAnnotation = Assert.Single(containerResource.Annotations.OfType<ContainerImageAnnotation>());
        Assert.Equal(MongoDBCommunitySearchContainerImageTags.ServerTag, containerAnnotation.Tag);
        Assert.Equal(MongoDBCommunitySearchContainerImageTags.ServerImage, containerAnnotation.Image);
        Assert.Equal(MongoDBCommunitySearchContainerImageTags.Registry, containerAnnotation.Registry);

        var argsAnnotations = containerResource.Annotations.OfType<CommandLineArgsCallbackAnnotation>();
        Assert.NotEmpty(argsAnnotations);
    }

    [Fact]
    public async Task AddMongoDBCommunityServerWithCustomReplicaSetName()
    {
        var appBuilder = DistributedApplication.CreateBuilder();

        var mongo = appBuilder.AddMongoDBCommunityServer("mongo", replicaSetName: "myrs");

        using var app = appBuilder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();

        var containerResource = Assert.Single(appModel.Resources.OfType<MongoDBCommunityServerResource>());
        Assert.Equal("myrs", containerResource.ReplicaSetName);
    }

    [Fact]
    public async Task MongoDBCommunityServerCreatesConnectionString()
    {
        var appBuilder = DistributedApplication.CreateBuilder();
        var mongo = appBuilder
            .AddMongoDBCommunityServer("mongo")
            .WithEndpoint(MongoDBCommunityServerResource.PrimaryEndpointName, e => e.AllocatedEndpoint = new AllocatedEndpoint(e, "localhost", 27017));

        using var app = appBuilder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();

        var connectionStringResource = Assert.Single(appModel.Resources.OfType<MongoDBCommunityServerResource>()) as IResourceWithConnectionString;
        var connectionString = await connectionStringResource.GetConnectionStringAsync();

        Assert.Equal("mongodb://localhost:27017/?replicaSet=rs0&directConnection=true", connectionString);
        Assert.Equal("mongodb://{mongo.bindings.tcp.host}:{mongo.bindings.tcp.port}/?replicaSet=rs0&directConnection=true", connectionStringResource.ConnectionStringExpression.ValueExpression);
    }

    [Fact]
    public async Task AddDatabaseAddsMongoDBCommunityDatabaseResource()
    {
        var appBuilder = DistributedApplication.CreateBuilder();
        var mongo = appBuilder.AddMongoDBCommunityServer("mongo");
        var db = mongo.AddDatabase("mydb");

        using var app = appBuilder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();

        var databaseResource = Assert.Single(appModel.Resources.OfType<MongoDBCommunityDatabaseResource>());
        Assert.Equal("mydb", databaseResource.Name);
        Assert.Equal("mydb", databaseResource.DatabaseName);
        Assert.Equal(mongo.Resource, databaseResource.Parent);
    }

    [Fact]
    public async Task AddDatabaseCreatesConnectionStringWithDatabaseName()
    {
        var appBuilder = DistributedApplication.CreateBuilder();
        var mongo = appBuilder
            .AddMongoDBCommunityServer("mongo")
            .WithEndpoint(MongoDBCommunityServerResource.PrimaryEndpointName, e => e.AllocatedEndpoint = new AllocatedEndpoint(e, "localhost", 27017));

        var db = mongo.AddDatabase("mydb", "testdb");

        using var app = appBuilder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();

        var connectionStringResource = Assert.Single(appModel.Resources.OfType<MongoDBCommunityDatabaseResource>()) as IResourceWithConnectionString;
        var connectionString = await connectionStringResource.GetConnectionStringAsync();

        Assert.Equal("mongodb://localhost:27017/testdb?replicaSet=rs0&directConnection=true", connectionString);
        Assert.Equal("mongodb://{mongo.bindings.tcp.host}:{mongo.bindings.tcp.port}/testdb?replicaSet=rs0&directConnection=true", connectionStringResource.ConnectionStringExpression.ValueExpression);
    }

    [Fact]
    public async Task WithCommunitySearchAddsMongotResource()
    {
        var appBuilder = DistributedApplication.CreateBuilder();
        var mongo = appBuilder.AddMongoDBCommunityServer("mongo")
            .WithCommunitySearch();

        using var app = appBuilder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();

        var serverResource = Assert.Single(appModel.Resources.OfType<MongoDBCommunityServerResource>());
        Assert.True(serverResource.IsCommunitySearchEnabled);

        var mongotResource = Assert.Single(appModel.Resources.OfType<MongotResource>());
        Assert.Equal("mongo-mongot", mongotResource.Name);
        Assert.Equal(serverResource, mongotResource.Parent);

        var containerAnnotation = Assert.Single(mongotResource.Annotations.OfType<ContainerImageAnnotation>());
        Assert.Equal(MongoDBCommunitySearchContainerImageTags.MongotTag, containerAnnotation.Tag);
        Assert.Equal(MongoDBCommunitySearchContainerImageTags.MongotImage, containerAnnotation.Image);
    }

    [Fact]
    public async Task WithCommunitySearchWithCustomNameAddsMongotResource()
    {
        var appBuilder = DistributedApplication.CreateBuilder();
        var mongo = appBuilder.AddMongoDBCommunityServer("mongo")
            .WithCommunitySearch(mongotName: "custom-mongot");

        using var app = appBuilder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();

        var mongotResource = Assert.Single(appModel.Resources.OfType<MongotResource>());
        Assert.Equal("custom-mongot", mongotResource.Name);
    }

    [Fact]
    public void WithDataVolumeAddsVolumeAnnotation()
    {
        var appBuilder = DistributedApplication.CreateBuilder();
        var mongo = appBuilder.AddMongoDBCommunityServer("mongo")
            .WithDataVolume();

        var volumeAnnotation = mongo.Resource.Annotations.OfType<ContainerMountAnnotation>().Single();
        Assert.Equal("/data/db", volumeAnnotation.Target);
    }

    [Fact]
    public void WithDataBindMountAddsBindMountAnnotation()
    {
        var appBuilder = DistributedApplication.CreateBuilder();
        var mongo = appBuilder.AddMongoDBCommunityServer("mongo")
            .WithDataBindMount("./data");

        var bindMountAnnotation = mongo.Resource.Annotations.OfType<ContainerMountAnnotation>().Single();
        Assert.EndsWith("data", bindMountAnnotation.Source);
        Assert.Equal("/data/db", bindMountAnnotation.Target);
    }
}
