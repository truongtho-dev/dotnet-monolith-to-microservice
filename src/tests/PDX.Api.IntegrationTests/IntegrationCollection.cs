namespace PDX.Api.IntegrationTests;

/// <summary>
/// Groups all integration test classes into one xUnit collection so they share a single
/// <see cref="PdxTestFactory"/> (one host + one test database) and run sequentially — they all
/// hit the same LocalDB test database, so parallel classes would clobber each other's data.
/// </summary>
[CollectionDefinition(nameof(IntegrationCollection))]
public sealed class IntegrationCollection : ICollectionFixture<PdxTestFactory>
{
}
