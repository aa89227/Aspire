var builder = DistributedApplication.CreateBuilder(args);

// Add MongoDB Community Server with replica set support
var mongo = builder.AddMongoDBCommunityServer("mongo")
    .WithDataVolume();

// Add Community Search for full-text and vector search capabilities
mongo.WithCommunitySearch();

// Add databases
var catalogDb = mongo.AddDatabase("catalogdb");
var ordersDb = mongo.AddDatabase("ordersdb");

builder.Build().Run();
