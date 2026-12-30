using Xunit;
using Xunit.Sdk;
using Xunit.v3;

// EnsureCreated creates tables only when the schema has no tables. Keep live tests
// serialized so concurrently running test classes never invalidate that precondition.
[assembly: Parallelization(Mode = ParallelMode.None)]
