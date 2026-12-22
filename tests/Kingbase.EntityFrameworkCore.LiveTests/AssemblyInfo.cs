using Xunit;

// EnsureCreated creates tables only when the schema has no tables. Keep live tests
// serialized so concurrently running test classes never invalidate that precondition.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
