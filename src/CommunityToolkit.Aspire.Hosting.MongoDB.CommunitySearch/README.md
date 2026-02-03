# CommunityToolkit.Aspire.Hosting.MongoDB.CommunitySearch

Provides extension methods and resource definitions for running MongoDB Community Server with Community Search (mongot) in Aspire.

## Features

- **MongoDB Community Server 8.2+**: Runs MongoDB Community Server with automatic replica set initialization
- **Community Search**: Optional mongot search engine for full-text and vector search capabilities
- **Database Resources**: Create database-scoped connection strings
- **Data Persistence**: Support for volumes and bind mounts

## Getting Started

### Installation

Install the package:

```bash
dotnet add package CommunityToolkit.Aspire.Hosting.MongoDB.CommunitySearch
```

### Basic Usage

Add MongoDB Community Server to your AppHost:

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var mongo = builder.AddMongoDBCommunityServer("mongo");

var db = mongo.AddDatabase("mydb");

builder.Build().Run();
```

### With Community Search

Enable full-text search and vector search:

```csharp
var mongo = builder.AddMongoDBCommunityServer("mongo")
    .WithCommunitySearch();

var db = mongo.AddDatabase("mydb");
```

### With Data Persistence

Use a volume for data persistence:

```csharp
var mongo = builder.AddMongoDBCommunityServer("mongo")
    .WithDataVolume();
```

Or use a bind mount:

```csharp
var mongo = builder.AddMongoDBCommunityServer("mongo")
    .WithDataBindMount("./mongo-data");
```

## Features Supported

### Replica Set

All MongoDB Community Server instances automatically initialize with a replica set (default name: `rs0`). This enables:
- Change streams
- Transactions
- Search capabilities (when used with Community Search)

You can customize the replica set name:

```csharp
var mongo = builder.AddMongoDBCommunityServer("mongo", replicaSetName: "myrs");
```

### Community Search (Advanced)

The `WithCommunitySearch()` method adds a mongot container to enable search infrastructure. However, **additional manual configuration is required** for mongot to function:

#### Requirements

1. **MongoDB Authentication**: MongoDB must be started with `--auth` flag
2. **Search Coordinator User**: Create a user with `searchCoordinator` role:
   ```javascript
   db.createUser({
     user: "mongotUser",
     pwd: "your-password",
     roles: [{ role: "searchCoordinator", db: "admin" }]
   })
   ```
3. **mongot Configuration**: Provide configuration files to the mongot container:
   - Password file at `/etc/mongot/secrets/passwordFile` (permissions: 600)
   - Configuration file at `/mongot-community/config.default.yml`

#### Configuration Example

```csharp
var mongo = builder.AddMongoDBCommunityServer("mongo")
    .WithCommunitySearch(mongot =>
    {
        mongot.WithBindMount("./mongot-config/passwordFile", "/etc/mongot/secrets/passwordFile", isReadOnly: true)
              .WithBindMount("./mongot-config/config.yml", "/mongot-community/config.default.yml", isReadOnly: true);
    });
```

#### Limitations

- **Search index management** commands (`createSearchIndexes`, `dropSearchIndex`) require MongoDB Atlas or AtlasCLI
- Community Search provides runtime infrastructure but not full Atlas Search feature parity
- For production search features, consider using MongoDB Atlas

#### Recommendation

For most use cases, MongoDB Community Server (without Community Search) provides:
- ✅ Replica set support
- ✅ Change streams
- ✅ Transactions
- ✅ Full database functionality

Community Search is an advanced feature for users who need local search development and are willing to handle the additional configuration complexity.

## Connection String Format

### Server Connection String

```
mongodb://{host}:{port}/?replicaSet=rs0&directConnection=true
```

### Database Connection String

```
mongodb://{host}:{port}/{databaseName}?replicaSet=rs0&directConnection=true
```

## Container Images

- MongoDB Community Server: `mongodb/mongodb-community-server:8.2.0-ubi9`
- MongoDB Community Search: `mongodb/mongodb-community-search:0.53.1`

## Feedback & Issues

If you encounter any issues or have suggestions, please [open an issue](https://github.com/CommunityToolkit/Aspire/issues).
