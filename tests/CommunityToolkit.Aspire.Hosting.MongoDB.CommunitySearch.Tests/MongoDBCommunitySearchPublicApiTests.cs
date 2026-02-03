// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace CommunityToolkit.Aspire.Hosting.MongoDB.CommunitySearch.Tests;

public class MongoDBCommunitySearchPublicApiTests
{
    [Fact]
    public void AddMongoDBCommunityServerShouldThrowWhenBuilderIsNull()
    {
        IDistributedApplicationBuilder builder = null!;
        const string name = "mongo";

        var action = () => builder.AddMongoDBCommunityServer(name);

        var exception = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(nameof(builder), exception.ParamName);
    }

    [Fact]
    public void AddMongoDBCommunityServerShouldThrowWhenNameIsNull()
    {
        var builder = new DistributedApplicationBuilder([]);
        string name = null!;

        var action = () => builder.AddMongoDBCommunityServer(name);

        var exception = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(nameof(name), exception.ParamName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithDataShouldThrowWhenBuilderIsNull(bool useVolume)
    {
        IResourceBuilder<MongoDBCommunityServerResource> builder = null!;

        Func<IResourceBuilder<MongoDBCommunityServerResource>>? action = null;

        if (useVolume)
        {
            action = () => builder.WithDataVolume();
        }
        else
        {
            const string source = "/data";

            action = () => builder.WithDataBindMount(source);
        }

        var exception = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(nameof(builder), exception.ParamName);
    }

    [Fact]
    public void WithDataBindMountShouldThrowWhenSourceIsNull()
    {
        var builder = new DistributedApplicationBuilder([]);
        var mongo = builder.AddMongoDBCommunityServer("mongo");

        string source = null!;

        var action = () => mongo.WithDataBindMount(source);

        var exception = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(nameof(source), exception.ParamName);
    }

    [Fact]
    public void WithDataVolumeShouldAddMountAnnotation()
    {
        var builder = new DistributedApplicationBuilder([]);
        var mongo = builder.AddMongoDBCommunityServer("mongo")
                            .WithDataVolume(name: null);
        using var app = builder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();
        var resource = appModel.Resources.OfType<MongoDBCommunityServerResource>().SingleOrDefault();

        Assert.NotNull(resource);
        Assert.Equal("mongo", resource.Name);

        Assert.True(resource.TryGetLastAnnotation(out ContainerMountAnnotation? mountAnnotation));
        Assert.EndsWith("-data", mountAnnotation.Source);
        Assert.Equal("/data/db", mountAnnotation.Target);
    }

    [Fact]
    public void WithNamedDataVolumeShouldAddMountAnnotation()
    {
        var builder = new DistributedApplicationBuilder([]);
        var mongo = builder.AddMongoDBCommunityServer("mongo")
                            .WithDataVolume("mydata");
        using var app = builder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();
        var resource = appModel.Resources.OfType<MongoDBCommunityServerResource>().SingleOrDefault();

        Assert.NotNull(resource);
        Assert.Equal("mongo", resource.Name);

        Assert.True(resource.TryGetLastAnnotation(out ContainerMountAnnotation? mountAnnotation));
        Assert.Equal("mydata", mountAnnotation.Source);
        Assert.Equal("/data/db", mountAnnotation.Target);
    }

    [Fact]
    public void WithDataBindMountShouldAddMountAnnotation()
    {
        var builder = new DistributedApplicationBuilder([]);
        var mongo = builder.AddMongoDBCommunityServer("mongo")
                            .WithDataBindMount("./mydata");
        using var app = builder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();
        var resource = appModel.Resources.OfType<MongoDBCommunityServerResource>().SingleOrDefault();

        Assert.NotNull(resource);
        Assert.Equal("mongo", resource.Name);

        Assert.True(resource.TryGetLastAnnotation(out ContainerMountAnnotation? mountAnnotation));
        Assert.EndsWith("mydata", mountAnnotation.Source);
        Assert.Equal("/data/db", mountAnnotation.Target);
    }

    [Fact]
    public void MongoDBCommunityServerResourceCtorShouldThrowWhenNameIsNull()
    {
        const string name = null!;

        var action = () => new MongoDBCommunityServerResource(name);

        var exception = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(nameof(name), exception.ParamName);
    }

    [Fact]
    public void MongoDBCommunityServerResourceCtorShouldThrowWhenReplicaSetNameIsNull()
    {
        const string name = "mongo";
        const string replicaSetName = null!;

        var action = () => new MongoDBCommunityServerResource(name, replicaSetName);

        var exception = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(nameof(replicaSetName), exception.ParamName);
    }

    [Fact]
    public void WithCommunitySearchShouldThrowWhenBuilderIsNull()
    {
        IResourceBuilder<MongoDBCommunityServerResource> builder = null!;

        var action = () => builder.WithCommunitySearch();

        var exception = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(nameof(builder), exception.ParamName);
    }

    [Fact]
    public void AddDatabaseShouldThrowWhenBuilderIsNull()
    {
        IResourceBuilder<MongoDBCommunityServerResource> builder = null!;
        const string name = "mydb";

        var action = () => builder.AddDatabase(name);

        var exception = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(nameof(builder), exception.ParamName);
    }

    [Fact]
    public void AddDatabaseShouldThrowWhenNameIsNull()
    {
        var builder = new DistributedApplicationBuilder([]);
        var mongo = builder.AddMongoDBCommunityServer("mongo");
        string name = null!;

        var action = () => mongo.AddDatabase(name);

        var exception = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(nameof(name), exception.ParamName);
    }
}
