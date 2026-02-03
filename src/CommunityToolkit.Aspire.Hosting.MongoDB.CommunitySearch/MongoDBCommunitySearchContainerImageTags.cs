// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace CommunityToolkit.Aspire.Hosting.MongoDB.CommunitySearch;

internal static class MongoDBCommunitySearchContainerImageTags
{
    public const string Registry = "docker.io";
    public const string ServerImage = "mongodb/mongodb-community-server";
    public const string ServerTag = "8.2.0-ubi9";
    public const string MongotImage = "mongodb/mongodb-community-search";
    public const string MongotTag = "0.53.1";
}
