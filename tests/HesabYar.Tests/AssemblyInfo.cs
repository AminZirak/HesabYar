using Xunit;

// AppTerms (the editable words) is shared static state, so tests must not run in parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
